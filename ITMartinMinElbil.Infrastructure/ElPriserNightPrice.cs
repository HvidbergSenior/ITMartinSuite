using System.Collections.Concurrent;
using System.Text.Json;
using ITMartinMinElbil.Application;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ITMartinMinElbil.Infrastructure;

/// <summary>
/// Reads free ElPriser's /api/snapshot (all-in prices incl. tariffs and moms) and averages the night hours kl. 0-6 of
/// the newest day it has. One call per area per 3 hours - ElPriser already caches Energinet, so no 429 risk here.
/// </summary>
public sealed class ElPriserNightPrice(IHttpClientFactory http, ILogger<ElPriserNightPrice> log) : INightPriceSource
{
    public const string ClientName = "elpriser";
    private static readonly TimeSpan Keep = TimeSpan.FromHours(3);
    private readonly ConcurrentDictionary<string, (DateTimeOffset At, NightPrice? Price)> _cache = new();

    public async Task<NightPrice?> GetAsync(string area, CancellationToken ct)
    {
        if (_cache.TryGetValue(area, out var hit) && DateTimeOffset.UtcNow - hit.At < Keep) return hit.Price;
        NightPrice? price = null;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            await using var s = await http.CreateClient(ClientName).GetStreamAsync($"/api/snapshot?area={area}&allIn=true", cts.Token);
            using var doc = await JsonDocument.ParseAsync(s, cancellationToken: cts.Token);
            price = Parse(doc.RootElement, area);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning("ElPriser night price {Area} failed: {Msg}", area, e.Message);
        }
        _cache[area] = (DateTimeOffset.UtcNow, price);
        return price;
    }

    /// <summary>The newest day (tomorrow when known) with all six night hours; null when there is none.</summary>
    internal static NightPrice? Parse(JsonElement root, string area)
    {
        foreach (var dayName in new[] { "tomorrow", "today" })
        {
            if (!root.TryGetProperty(dayName, out var day) || day.ValueKind != JsonValueKind.Object) continue;
            if (!day.TryGetProperty("hours", out var hours) || hours.ValueKind != JsonValueKind.Array) continue;
            var night = hours.EnumerateArray()
                .Select(h => (Start: h.GetProperty("start").GetDateTime(), Kr: h.GetProperty("krPerKwh").GetDouble()))
                .Where(h => h.Start.Hour < 6)
                .ToList();
            // Quarter prices give 24 rows for kl. 0-6, hour prices 6 - either way the whole night must be there.
            if (night.Select(h => h.Start.Hour).Distinct().Count() < 6) continue;
            return new(area, night.Average(h => h.Kr), DateOnly.FromDateTime(night[0].Start), "ElPriser (Energinet), alt inkl.");
        }
        return null;
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddMinElbilInfrastructure(this IServiceCollection services, string elPriserUrl)
    {
        services.AddHttpClient(ElPriserNightPrice.ClientName, c => c.BaseAddress = new Uri(elPriserUrl));
        services.AddSingleton<INightPriceSource, ElPriserNightPrice>();
        return services;
    }
}
