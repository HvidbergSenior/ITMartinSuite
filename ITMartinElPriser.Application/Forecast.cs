using Microsoft.Extensions.Logging;

using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Application;

/// <summary>Forecast runs: the newest is the coming days, older ones are kept to check how well it guessed.</summary>
public interface IForecastSource
{
    Task<List<DateOnly>> IssuedAsync(string area, CancellationToken ct = default);
    Task<ForecastRun?> RunAsync(string area, DateOnly issued, CancellationToken ct = default);
}

/// <summary>The days after the real prices, as a guess with a 90 % interval (user 2026-12-02). The interval is measured,
/// not trusted: once a day the past runs are held up against the prices that came, and the band is stretched until 9 of
/// 10 hours fall inside. Until that is done the page uses the stretch measured when this was built.</summary>
public sealed class ForecastUseCases(IForecastSource source, IPriceSource prices, ILogger<ForecastUseCases> logger)
{
    /// <summary>Only the newest runs count - the model changes, and the weather of the last two months says most.</summary>
    private const int CheckRuns = 60;
    private readonly Dictionary<string, (Stretches Stretch, DateOnly Day)> _stretch = new();
    // One measuring at a time per area, and a failed one (Energinet's 429) waits 30 minutes - never once per page load.
    private readonly Dictionary<string, DateTime> _nextTry = new();
    private readonly object _lock = new();

    public sealed record Answer(List<ForecastDayView> Days, Stretches Stretch);

    /// <param name="lastKnown">The last day with real prices (tomorrow after ~13, else today).</param>
    public async Task<Answer> DaysAsync(HouseholdSettings s, DateOnly lastKnown, CancellationToken ct = default)
    {
        var area = s.PriceArea;
        var issued = await source.IssuedAsync(area, ct);
        if (issued.Count == 0 || await source.RunAsync(area, issued[^1], ct) is not { } run) return new([], Stretches.Fallback);
        var stretch = StretchFor(area);
        return new(ForecastBand.Price(run, stretch, s, lastKnown), stretch);
    }

    // The measured stretch if today's is done; else start measuring in the background and use what there is.
    private Stretches StretchFor(string area)
    {
        var today = DateOnly.FromDateTime(DkTime.Now);
        lock (_lock)
        {
            _stretch.TryGetValue(area, out var have);
            if (have.Stretch is not null && have.Day == today) return have.Stretch;
            if (!_nextTry.TryGetValue(area, out var next) || DateTime.UtcNow >= next)
            {
                _nextTry[area] = DateTime.UtcNow.AddMinutes(30);
                _ = Task.Run(() => MeasureAsync(area, today));
            }
            return have.Stretch ?? Stretches.Fallback;
        }
    }

    private async Task MeasureAsync(string area, DateOnly today)
    {
        try
        {
            var issued = (await source.IssuedAsync(area)).Where(d => d < today).TakeLast(CheckRuns).ToList();
            if (issued.Count == 0) return;
            // The real prices of every day those runs guessed, hour averages, in one Energinet call.
            var real = (await prices.GetRangeAsync(issued[0], today, area))
                .GroupBy(p => new DateTime(p.TimeDk.Year, p.TimeDk.Month, p.TimeDk.Day, p.TimeDk.Hour, 0, 0))
                .ToDictionary(g => g.Key, g => g.Average(p => p.PriceKrPerKwh));
            var checks = new List<ForecastCheck>();
            foreach (var day in issued)
            {
                if (await source.RunAsync(area, day) is not { } run) continue;
                foreach (var h in run.Hours)
                    if (real.TryGetValue(h.StartDk, out var actual))
                        checks.Add(new ForecastCheck(DateOnly.FromDateTime(h.StartDk).DayNumber - day.DayNumber, h.Spot, h.Low, h.High, actual));
                await Task.Delay(200);   // polite to a free service
            }
            if (checks.Count == 0) return;   // no real prices came back - try again in 30 minutes
            var stretch = ForecastBand.StretchPerDay(checks);
            lock (_lock) _stretch[area] = (stretch, today);
            logger.LogInformation("Forecast {Area}: {Checks} hours checked, source band held {Held:P0}, stretch {All:0.00}",
                area, checks.Count, stretch.SourceHeld, stretch.All);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Forecast check failed for {Area}", area);
        }
    }
}
