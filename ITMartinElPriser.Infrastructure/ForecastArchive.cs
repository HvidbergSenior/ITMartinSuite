using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

using ITMartinElPriser.Application;
using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Infrastructure;

/// <summary>elpriser.org's forecast runs (free, no key; https://elpriser.org/api). The archive gives every daily run as the
/// model wrote it - raw spot DKK/MWh ex VAT with P10/P90 - so the newest run is today's forecast and the older ones are what
/// the band is checked against. A past run never changes (kept for good); the run list is read at most once an hour.</summary>
public sealed class ForecastArchive(HttpClient http, ILogger<ForecastArchive> logger) : IForecastSource
{
    private const string BaseUrl = "https://elpriser.org/api/forecast/archive";
    private readonly Dictionary<string, (List<DateOnly> Issued, DateTime At)> _lists = new();
    private readonly Dictionary<string, (ForecastRun Run, DateTime At)> _runs = new();
    private readonly object _lock = new();

    public async Task<List<DateOnly>> IssuedAsync(string area, CancellationToken ct = default)
    {
        lock (_lock)
            if (_lists.TryGetValue(area, out var l) && DateTime.UtcNow - l.At < TimeSpan.FromHours(1)) return l.Issued;
        try
        {
            var list = await http.GetFromJsonAsync<IssuedList>($"{BaseUrl}?area={area}", ct);
            var issued = (list?.Issued ?? []).Select(DateOnly.Parse).OrderBy(d => d).ToList();
            lock (_lock) _lists[area] = (issued, DateTime.UtcNow);
            return issued;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Forecast run list failed for {Area}", area);
            lock (_lock) return _lists.TryGetValue(area, out var stale) ? stale.Issued : [];
        }
    }

    public async Task<ForecastRun?> RunAsync(string area, DateOnly issued, CancellationToken ct = default)
    {
        var key = $"{area}|{issued:yyyy-MM-dd}";
        // Today's run can be redone a few times a day; older runs are final.
        var today = DateOnly.FromDateTime(DkTime.Now);
        lock (_lock)
            if (_runs.TryGetValue(key, out var r) && (issued < today || DateTime.UtcNow - r.At < TimeSpan.FromHours(1))) return r.Run;
        try
        {
            var raw = await http.GetFromJsonAsync<RunJson>($"{BaseUrl}?area={area}&issued={issued:yyyy-MM-dd}", ct);
            var hours = (raw?.Days ?? [])
                .Where(d => d.Type == "forecast")
                .SelectMany(d => d.Prices.Where(p => p.Spot is not null && p.Min is not null && p.Max is not null)
                    .Select(p => new ForecastHour(DateOnly.Parse(d.Date).ToDateTime(new TimeOnly(p.Hour, 0)),
                        p.Spot!.Value / 1000, p.Min!.Value / 1000, p.Max!.Value / 1000)))
                .OrderBy(h => h.StartDk).ToList();
            var run = new ForecastRun(issued, hours);
            lock (_lock) _runs[key] = (run, DateTime.UtcNow);
            return run;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Forecast run {Issued} failed for {Area}", issued, area);
            lock (_lock) return _runs.TryGetValue(key, out var stale) ? stale.Run : null;
        }
    }

    private sealed class IssuedList
    {
        [JsonPropertyName("issued")] public List<string>? Issued { get; set; }
    }

    private sealed class RunJson
    {
        [JsonPropertyName("days")] public List<DayJson>? Days { get; set; }
    }

    private sealed class DayJson
    {
        [JsonPropertyName("date")] public string Date { get; set; } = "";
        [JsonPropertyName("type")] public string Type { get; set; } = "";
        [JsonPropertyName("prices")] public List<HourJson> Prices { get; set; } = [];
    }

    private sealed class HourJson
    {
        [JsonPropertyName("hour")] public int Hour { get; set; }
        [JsonPropertyName("spot_dkk_mwh")] public double? Spot { get; set; }
        [JsonPropertyName("spot_min_dkk_mwh")] public double? Min { get; set; }
        [JsonPropertyName("spot_max_dkk_mwh")] public double? Max { get; set; }
    }
}
