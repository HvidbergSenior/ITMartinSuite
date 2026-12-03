namespace ITMartinElPriser.Domain;

// "Is today dear in general?" (user 2026-12-03: "a TAG that says today is extremely expensive in general"). The answer comes
// from REAL prices only - today's average held up against the last 30 days, in the household's own kr. A guess never
// decides it. And "what about the next days?" in one honest word per day: only "cheaper"/"dearer" when the whole 90 %
// interval is on one side of today, else "too uncertain".

public enum DayKind { Normal, ExtremelyDear }

/// <param name="TodayAvg">Today's average kr/kWh (household's own price).</param>
/// <param name="NormalAvg">The middle (median) day of the last days.</param>
/// <param name="DearerThan">How many of the last days today is dearer than.</param>
/// <param name="Days">How many past days were compared.</param>
public sealed record DayLevelAnswer(DayKind Kind, double TodayAvg, double NormalAvg, int DearerThan, int Days)
{
    public bool IsExtremelyDear => Kind == DayKind.ExtremelyDear;
}

public enum ForecastVerdict { Cheaper, Dearer, Uncertain }

public static class DayLevel
{
    /// <summary>Fewer past days than this = no answer (a new month of data is not "normal").</summary>
    public const int MinDays = 20;
    /// <summary>Today must be dearer than this share of the past days (top ~10 %)...</summary>
    public const double DearShare = 0.9;
    /// <summary>...AND clearly above the normal day: in a flat month the dearest day is not "extreme".</summary>
    public const double AboveNormal = 1.25;

    /// <summary>Each past day's average kr/kWh, priced for the household (all-in or spot, as set). Days with fewer than
    /// 20 hours of prices are left out.</summary>
    public static List<double> DailyAverages(IEnumerable<PricePoint> past, HouseholdSettings s) =>
        [.. past.Select(p => PriceBreakdownCalculator.Compute(p, s))
            .GroupBy(p => DateOnly.FromDateTime(p.TimeDk))
            .Where(g => g.Select(p => p.TimeDk.Hour).Distinct().Count() >= 20)
            .Select(g => g.Average(p => p.KrPerKwh(s.ShowAllIn)))];

    /// <summary>Null = too few past days to say what normal is.</summary>
    public static DayLevelAnswer? For(double todayAvg, IReadOnlyList<double> pastDailyAvgs)
    {
        if (pastDailyAvgs.Count < MinDays) return null;
        var sorted = pastDailyAvgs.OrderBy(x => x).ToList();
        var median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        var dearerThan = sorted.Count(x => todayAvg > x);
        var extreme = dearerThan >= DearShare * sorted.Count && todayAvg >= AboveNormal * median;
        return new DayLevelAnswer(extreme ? DayKind.ExtremelyDear : DayKind.Normal, todayAvg, median, dearerThan, sorted.Count);
    }

    /// <summary>A forecast day against today's real average: cheaper/dearer only when its whole interval is on one side.</summary>
    public static ForecastVerdict Compare(ForecastDayView day, double todayAvg) =>
        day.AvgHigh < todayAvg ? ForecastVerdict.Cheaper
        : day.AvgLow > todayAvg ? ForecastVerdict.Dearer
        : ForecastVerdict.Uncertain;

    /// <summary>One thing to do on a dear day (ADHD: one action, not a list). Tomorrow's real prices win over the guess.</summary>
    /// <param name="tomorrowAvg">Tomorrow's real average, null before ~13:00.</param>
    /// <param name="firstGuess">The first guessed day, null when there is no guess.</param>
    public static string DearDayAdvice(DayLevelAnswer dl, double? tomorrowAvg, ForecastDayView? firstGuess)
    {
        const string useCheap = "Vent med det, der kan vente – og brug de billigste timer.";
        if (tomorrowAvg is { } tm)
            return tm < dl.TodayAvg * 0.85 ? $"Vent med det, der kan vente – i morgen er billigere (snit {tm.ToString("0.00", new System.Globalization.CultureInfo("da-DK"))} kr)." : useCheap;
        if (firstGuess is not null && Compare(firstGuess, dl.TodayAvg) == ForecastVerdict.Cheaper)
            return "Vent med det, der kan vente – i morgen ser billigere ud.";
        return useCheap;
    }
}
