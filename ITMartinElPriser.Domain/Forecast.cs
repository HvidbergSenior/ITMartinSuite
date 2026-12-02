namespace ITMartinElPriser.Domain;

// The coming days after the real prices (user 2026-12-02: "add estimation maybe some kind of interval like with 90 pct within
// this"). The guess comes from elpriser.org's weather model; this file only works with plain numbers.

/// <summary>One forecast hour, raw spot in kr/kWh ex VAT: the model's middle and its own band (said to be 80 %).</summary>
public sealed record ForecastHour(DateTime StartDk, double Spot, double Low, double High);

/// <summary>One forecast run, as made on <paramref name="Issued"/>. Only guessed hours - never published prices.</summary>
public sealed record ForecastRun(DateOnly Issued, List<ForecastHour> Hours);

/// <summary>A past forecast hour next to the price that really came (spot kr/kWh).</summary>
public sealed record ForecastCheck(int DaysAhead, double Spot, double Low, double High, double Actual);

/// <summary>One coming hour in the household's own kr (all-in or spot, as set), with the 90 % interval.</summary>
public sealed record ForecastHourView(DateTime Start, double Kr, double LowKr, double HighKr);

public sealed record ForecastDayView(DateOnly Date, List<ForecastHourView> Hours)
{
    public double Avg => Hours.Average(h => h.Kr);
    // The day's interval = the hours' intervals averaged. A little wide rather than too narrow: errors within a day
    // mostly go the same way.
    public double AvgLow => Hours.Average(h => h.LowKr);
    public double AvgHigh => Hours.Average(h => h.HighKr);
    public ForecastHourView Cheapest => Hours.MinBy(h => h.Kr)!;
}

public static class ForecastBand
{
    public const double Coverage = 0.9;
    /// <summary>Used until enough past forecasts are checked. Measured 2026-12-02 on 58 runs, DK1: the source's "80 %"
    /// band held only 63 % of the hours; stretching it 2.2-3.0 times (2.5 overall) held 90 %.</summary>
    public const double FallbackStretch = 2.5;
    public const int MinChecks = 300;

    // A side of the band that is (nearly) zero would never stretch: each side is at least a quarter of the whole band.
    private static (double Down, double Up) Sides(double spot, double low, double high)
    {
        var floor = Math.Max(0, high - low) / 4;
        return (Math.Max(spot - low, floor), Math.Max(high - spot, floor));
    }

    /// <summary>How many times the band must be stretched for this past hour's real price to fall inside it.</summary>
    public static double Needed(ForecastCheck c)
    {
        var (down, up) = Sides(c.Spot, c.Low, c.High);
        var miss = c.Actual - c.Spot;
        if (miss == 0) return 0;
        var side = miss > 0 ? up : down;
        return side > 0 ? Math.Abs(miss) / side : double.PositiveInfinity;
    }

    /// <summary>The smallest stretch that puts <paramref name="coverage"/> of the past hours inside the band (never below 1).
    /// Too few checks = the measured fallback.</summary>
    public static double Stretch(IEnumerable<ForecastCheck> checks, double coverage = Coverage)
    {
        var need = checks.Select(Needed).OrderBy(x => x).ToList();
        if (need.Count < MinChecks) return FallbackStretch;
        var k = need[Math.Clamp((int)Math.Ceiling(coverage * need.Count) - 1, 0, need.Count - 1)];
        return double.IsFinite(k) ? Math.Max(1, k) : FallbackStretch;
    }

    /// <summary>A stretch per "days ahead" (the error grows the further out), each falling back to the overall one.</summary>
    public static Stretches StretchPerDay(IReadOnlyCollection<ForecastCheck> checks)
    {
        var all = Stretch(checks);
        var per = checks.GroupBy(c => c.DaysAhead).Where(g => g.Count() >= MinChecks).ToDictionary(g => g.Key, g => Stretch(g));
        var held = checks.Count == 0 ? (double?)null : checks.Count(c => Needed(c) <= 1) / (double)checks.Count;
        return new Stretches(all, per, checks.Count, held);
    }

    public static (double Low, double High) Widen(double spot, double low, double high, double stretch)
    {
        var (down, up) = Sides(spot, low, high);
        return (spot - stretch * down, spot + stretch * up);
    }

    /// <summary>The run's days after <paramref name="lastKnown"/> (the last day with real prices), priced for the household.
    /// Only whole days.</summary>
    public static List<ForecastDayView> Price(ForecastRun run, Stretches stretch, HouseholdSettings s, DateOnly lastKnown)
    {
        double Kr(DateTime t, double spot) =>
            PriceBreakdownCalculator.Compute(new PricePoint { TimeDk = t, PriceKrPerKwh = spot }, s).KrPerKwh(s.ShowAllIn);

        return [.. run.Hours
            .Where(h => DateOnly.FromDateTime(h.StartDk) > lastKnown)
            .GroupBy(h => DateOnly.FromDateTime(h.StartDk))
            .Where(g => g.Count() >= 23)   // 23/25 on the clock-change days
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var k = stretch.For(g.Key.DayNumber - run.Issued.DayNumber);
                return new ForecastDayView(g.Key, [.. g.OrderBy(h => h.StartDk).Select(h =>
                {
                    var (lo, hi) = Widen(h.Spot, h.Low, h.High, k);
                    return new ForecastHourView(h.StartDk, Kr(h.StartDk, h.Spot), Kr(h.StartDk, lo), Kr(h.StartDk, hi));
                })]);
            })];
    }
}

/// <param name="Checked">How many past hours the stretch was measured on (0 = the fallback).</param>
/// <param name="SourceHeld">Share of those hours inside the source's own band, unstretched.</param>
public sealed record Stretches(double All, IReadOnlyDictionary<int, double> PerDay, int Checked, double? SourceHeld)
{
    public static readonly Stretches Fallback = new(ForecastBand.FallbackStretch, new Dictionary<int, double>(), 0, null);
    public double For(int daysAhead) => PerDay.TryGetValue(daysAhead, out var k) ? k : All;
}
