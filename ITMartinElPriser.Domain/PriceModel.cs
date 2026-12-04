namespace ITMartinElPriser.Domain;

public sealed record HourBar(DateTime Start, double KrPerKwh, bool IsNow, bool IsPast, double Rank01);

// Cost of running one appliance from a given start: every 15-minute slot the
// machine is on contributes its share of the run's kWh at that slot's price.
public sealed record RunOption(DateTime Start, DateTime End, double CostKr, double AvgKrPerKwh);

/// <summary>The part of a run inside one clock hour: its kWh and what they cost there.</summary>
/// KrPerKwh is the real price of those quarters - not worked back from the rounded kr (0,1 kWh x 6,65 = 0,665 -> "0,67"
/// gave "6,70", user's ss 2026-12-04: three different prices "now").
public sealed record RunHour(DateTime Start, DateTime End, double Kwh, double CostKr, double KrPerKwh);

public sealed class ApplianceView
{
    public required Appliance Appliance { get; init; }
    public RunOption? Now { get; init; }
    public RunOption? CheapestToday { get; init; }
    public RunOption? CheapestTomorrow { get; init; }
    public RunOption? DearestUpcoming { get; init; }
}

public sealed class DayView
{
    public required DateOnly Date { get; init; }
    public required List<HourBar> Hours { get; init; }
    // The same day in 15-minute steps (prices change every quarter; user 2026-11-26 "add quarterly").
    // Start = the quarter's start; IsNow/IsPast/Rank01 are per quarter, Rank01 on the day's quarter min/max.
    public List<HourBar> Quarters { get; init; } = [];
    public required double Min { get; init; }
    public required double Max { get; init; }
    public required double Avg { get; init; }
    public HourBar? Cheapest => Hours.MinBy(h => h.KrPerKwh);
    public HourBar? Dearest => Hours.MaxBy(h => h.KrPerKwh);
}

public sealed class PriceSnapshot
{
    public required DateTime At { get; init; }
    public required bool AllIn { get; init; }
    public required bool HasData { get; init; }
    public double? NowKrPerKwh { get; init; }
    // 0 = cheapest slot of the day, 1 = dearest - drives the colour of the big number.
    public double? NowRank01 { get; init; }
    public DayView? Today { get; init; }
    public DayView? Tomorrow { get; init; }
    public List<ApplianceView> Appliances { get; init; } = [];

    /// <summary>The hour columns from now and <paramref name="hours"/> on, today and tomorrow. The "nu" column carries the
    /// price of THIS quarter, the same number as "Hvad er med i prisen?" and the run's first line (user's ss 2026-12-04:
    /// the hour average 6,74 next to 6,65 looked like two prices for the same moment).</summary>
    public List<HourBar> Strip(DateTime now, int hours)
    {
        var end = now.AddHours(hours);
        var quarter = (Today?.Quarters ?? []).Concat(Tomorrow?.Quarters ?? []).FirstOrDefault(q => q.IsNow);
        return [.. (Today?.Hours ?? []).Concat(Tomorrow?.Hours ?? [])
            .Where(h => !h.IsPast && h.Start < end)
            .Select(h => h.IsNow && quarter is not null ? h with { KrPerKwh = quarter.KrPerKwh } : h)];
    }
}

public static class PriceModel
{
    private const int SlotMinutes = 15;

    public static PriceSnapshot Build(List<PricePoint> raw, HouseholdSettings s, IEnumerable<Appliance> householdAppliances, DateTime now)
    {

        var allIn = s.ShowAllIn;
        var points = raw.Select(p => PriceBreakdownCalculator.Compute(p, s)).OrderBy(p => p.TimeDk).ToList();
        if (points.Count == 0)
            return new PriceSnapshot { At = now, AllIn = allIn, HasData = false };

        var today = DateOnly.FromDateTime(now);
        var tomorrow = today.AddDays(1);

        var todayView = BuildDay(points, today, now, allIn);
        var tomorrowView = BuildDay(points, tomorrow, now, allIn);

        var slotNow = points.LastOrDefault(p => p.TimeDk <= now);
        double? nowPrice = slotNow?.KrPerKwh(allIn);
        double? rank = null;
        if (nowPrice is { } np && todayView is { } tv && tv.Max > tv.Min)
            rank = (np - tv.Min) / (tv.Max - tv.Min);

        var appliances = householdAppliances.OrderBy(a => a.SortOrder)
            .Select(a => BuildAppliance(a, points, s, now, allIn))
            .ToList();

        return new PriceSnapshot
        {
            At = now,
            AllIn = allIn,
            HasData = true,
            NowKrPerKwh = nowPrice,
            NowRank01 = rank,
            Today = todayView,
            Tomorrow = tomorrowView,
            Appliances = appliances,
        };
    }

    private static DayView? BuildDay(List<PricedPoint> points, DateOnly date, DateTime now, bool allIn)
    {
        var day = points.Where(p => DateOnly.FromDateTime(p.TimeDk) == date).ToList();
        if (day.Count < 4) return null; // nothing published yet for that day

        var hours = day.GroupBy(p => p.TimeDk.Hour)
            .Select(g => (Start: date.ToDateTime(new TimeOnly(g.Key, 0)), Price: g.Average(p => p.KrPerKwh(allIn))))
            .OrderBy(h => h.Start)
            .ToList();
        var min = hours.Min(h => h.Price);
        var max = hours.Max(h => h.Price);

        var bars = hours.Select(h => new HourBar(
            h.Start,
            Math.Round(h.Price, 3),
            IsNow: now >= h.Start && now < h.Start.AddHours(1),
            IsPast: h.Start.AddHours(1) <= now,
            Rank01: max > min ? (h.Price - min) / (max - min) : 0.5)).ToList();

        var quarters = day.GroupBy(p => new DateTime(p.TimeDk.Year, p.TimeDk.Month, p.TimeDk.Day, p.TimeDk.Hour, p.TimeDk.Minute / SlotMinutes * SlotMinutes, 0))
            .Select(g => (Start: g.Key, Price: g.Average(p => p.KrPerKwh(allIn))))
            .ToList();
        // Hourly data (older days): each hour becomes 4 equal quarters, so the chart still has one column per quarter.
        if (quarters.Count <= hours.Count)
            quarters = [.. hours.SelectMany(h => Enumerable.Range(0, 60 / SlotMinutes).Select(i => (Start: h.Start.AddMinutes(i * SlotMinutes), h.Price)))];
        quarters = [.. quarters.OrderBy(q => q.Start)];
        var qMin = quarters.Min(q => q.Price);
        var qMax = quarters.Max(q => q.Price);
        var qBars = quarters.Select(q => new HourBar(
            q.Start,
            Math.Round(q.Price, 3),
            IsNow: now >= q.Start && now < q.Start.AddMinutes(SlotMinutes),
            IsPast: q.Start.AddMinutes(SlotMinutes) <= now,
            Rank01: qMax > qMin ? (q.Price - qMin) / (qMax - qMin) : 0.5)).ToList();

        return new DayView { Date = date, Hours = bars, Quarters = qBars, Min = min, Max = max, Avg = hours.Average(h => h.Price) };
    }

    private static ApplianceView BuildAppliance(Appliance a, List<PricedPoint> points, HouseholdSettings s, DateTime now, bool allIn)
    {
        var slots = Math.Max(1, (int)Math.Round(a.DurationHours * 60 / SlotMinutes));
        var kwhPerSlot = a.KwhPerRun / slots;

        // Every start on the 15-minute grid from now on, priced across the full run.
        var options = new List<RunOption>();
        for (var i = 0; i + slots <= points.Count; i++)
        {
            var start = points[i].TimeDk;
            if (start.AddMinutes(SlotMinutes) <= now) continue; // the current slot counts as "now"
            var run = points.Skip(i).Take(slots).ToList();
            // A gap in the data (tomorrow not published yet) must not be
            // bridged silently - only contiguous slots count.
            if (run[^1].TimeDk != start.AddMinutes(SlotMinutes * (slots - 1))) continue;
            var cost = run.Sum(p => p.KrPerKwh(allIn) * kwhPerSlot);
            options.Add(new RunOption(start, start.AddHours(a.DurationHours), Math.Round(cost, 2), Math.Round(cost / a.KwhPerRun, 3)));
        }

        var today = DateOnly.FromDateTime(now);
        bool Awake(RunOption o) => !IsQuiet(o.Start, s);

        return new ApplianceView
        {
            Appliance = a,
            Now = options.FirstOrDefault(),
            CheapestToday = options.Where(o => DateOnly.FromDateTime(o.Start) == today && Awake(o)).MinBy(o => o.CostKr),
            CheapestTomorrow = options.Where(o => DateOnly.FromDateTime(o.Start) == today.AddDays(1) && Awake(o)).MinBy(o => o.CostKr),
            DearestUpcoming = options.Where(o => DateOnly.FromDateTime(o.Start) == today).MaxBy(o => o.CostKr),
        };
    }

    // Price one concrete run starting at `start` (snapped to the 15-min grid).
    // Null when the price curve does not cover the whole run.
    public static RunOption? CostOfRun(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateTime start) =>
        CostOfRun(Priced(raw, s), s.ShowAllIn, a, start);

    // Every price worked out once, in time order. The loops below used to do this again for EVERY start they tried
    // (192 starts x ~200 points, twice per screen update) - switching machine on the front page was slow (user 2026-10-21).
    private static List<PricedPoint> Priced(List<PricePoint> raw, HouseholdSettings s) =>
        raw.Select(p => PriceBreakdownCalculator.Compute(p, s)).OrderBy(p => p.TimeDk).ToList();

    private static RunOption? CostOfRun(List<PricedPoint> points, bool allIn, Appliance a, DateTime start)
    {
        var slots = Math.Max(1, (int)Math.Round(a.DurationHours * 60 / SlotMinutes));
        var snapped = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute / SlotMinutes * SlotMinutes, 0);
        var i = points.FindIndex(p => p.TimeDk == snapped);
        if (i < 0 || i + slots > points.Count) return null;
        var run = points.Skip(i).Take(slots).ToList();
        if (run[^1].TimeDk != snapped.AddMinutes(SlotMinutes * (slots - 1))) return null;
        var cost = run.Sum(p => p.KrPerKwh(allIn) * a.KwhPerRun / slots);
        return new RunOption(snapped, snapped.AddHours(a.DurationHours), Math.Round(cost, 2), Math.Round(cost / a.KwhPerRun, 3));
    }

    /// <summary>How far ahead the front page looks for the cheapest start (user 2026-10-21: "it should suggest the cheapest
    /// within the next half day not 14,5 hours").</summary>
    public const int SearchHours = 12;

    // The cheapest start from `from` and the next SearchHours on, outside the quiet hours -
    // what the front page suggests (user 2026-10-19: "change it to cheapest"). Earliest wins a tie. Null when no
    // whole run fits in the known prices. night = also starts in the quiet hours (user 2026-10-20: "also at night" -
    // a machine with a delayed start can run while you sleep).
    public static RunOption? CheapestFrom(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateTime from, bool night = false)
    {
        var t = new DateTime(from.Year, from.Month, from.Day, from.Hour, from.Minute / SlotMinutes * SlotMinutes, 0);
        RunOption? best = null;
        var points = Priced(raw, s);
        for (var end = t.AddHours(SearchHours); t < end; t = t.AddMinutes(SlotMinutes))
        {
            if ((!night && IsQuiet(t, s)) || CostOfRun(points, s.ShowAllIn, a, t) is not { } o) continue;
            if (best is null || o.CostKr < best.CostKr) best = o;
        }
        return best;
    }

    // The cheapest run that starts now or later and is DONE before night begins (user 2026-11-26: "billigst før natten").
    // Null when it is night already, or no whole run fits before the quiet hours.
    public static RunOption? CheapestBeforeNight(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateTime from)
    {
        var t = new DateTime(from.Year, from.Month, from.Day, from.Hour, from.Minute / SlotMinutes * SlotMinutes, 0);
        if (IsQuiet(t, s)) return null;
        var night = t;
        while (!IsQuiet(night, s) && night < t.AddDays(1)) night = night.AddMinutes(SlotMinutes);
        RunOption? best = null;
        var points = Priced(raw, s);
        for (; t.AddHours(a.DurationHours) <= night; t = t.AddMinutes(SlotMinutes))
            if (CostOfRun(points, s.ShowAllIn, a, t) is { } o && (best is null || o.CostKr < best.CostKr)) best = o;
        return best;
    }

    // The cheapest run that STARTS during the coming night (quiet hours, 23-06 by default) - for a machine with a timer
    // (user 2026-11-26: "billigst during night ... if tidsindstille"). Null when the night's prices are not out yet.
    public static RunOption? CheapestAtNight(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateTime from)
    {
        var t = new DateTime(from.Year, from.Month, from.Day, from.Hour, from.Minute / SlotMinutes * SlotMinutes, 0);
        var limit = t.AddDays(1);
        while (!IsQuiet(t, s) && t < limit) t = t.AddMinutes(SlotMinutes);   // to the start of the night (or now, if night)
        RunOption? best = null;
        var points = Priced(raw, s);
        for (; IsQuiet(t, s) && t < limit; t = t.AddMinutes(SlotMinutes))
            if (CostOfRun(points, s.ShowAllIn, a, t) is { } o && (best is null || o.CostKr < best.CostKr)) best = o;
        return best;
    }

    // Best and worst start for this appliance on a given day (whole day, no
    // quiet-hour filter - it is "what could it have cost", not a suggestion).
    public static (RunOption? Cheapest, RunOption? Dearest) DayRange(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateOnly day)
    {
        var options = new List<RunOption>();
        var points = Priced(raw, s);
        for (var t = day.ToDateTime(TimeOnly.MinValue); t < day.AddDays(1).ToDateTime(TimeOnly.MinValue); t = t.AddMinutes(SlotMinutes))
            if (CostOfRun(points, s.ShowAllIn, a, t) is { } o) options.Add(o);
        return (options.MinBy(o => o.CostKr), options.MaxBy(o => o.CostKr));
    }

    // One run split per clock hour (user 2026-11-27: "kl. 14: 0,5 kWh × 3,39 kr. = 1,70 kr."). The kWh are spread evenly
    // like in CostOfRun, so the lines add up to the run's own cost. Empty when not all prices are known.
    public static List<RunHour> RunHours(List<PricePoint> raw, HouseholdSettings s, Appliance a, DateTime start)
    {
        var points = Priced(raw, s);
        var t = new DateTime(start.Year, start.Month, start.Day, start.Hour, start.Minute / SlotMinutes * SlotMinutes, 0);
        var end = t.AddMinutes(Math.Max(1, (int)Math.Round(a.DurationHours * 60 / SlotMinutes)) * SlotMinutes);
        var result = new List<RunHour>();
        while (t < end)
        {
            var next = new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0).AddHours(1);
            if (next > end) next = end;
            var hours = (next - t).TotalHours;
            var kwh = a.KwhPerRun * hours / a.DurationHours;
            if (CostOfRun(points, s.ShowAllIn, new Appliance { KwhPerRun = kwh, DurationHours = hours }, t) is not { } part) return [];
            result.Add(new RunHour(t, next, kwh, part.CostKr, part.AvgKrPerKwh));
            t = next;
        }
        return result;
    }

    public static bool IsQuiet(DateTime t, HouseholdSettings s)
    {
        var h = t.Hour;
        if (s.QuietFromHour == s.QuietToHour) return false;
        return s.QuietFromHour < s.QuietToHour
            ? h >= s.QuietFromHour && h < s.QuietToHour
            : h >= s.QuietFromHour || h < s.QuietToHour;
    }
}
