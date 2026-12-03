using ITMartinElPriser.Domain;

namespace ITMartinMitEl.Domain;

/// <summary>What the meter shape suggests. CatalogId = the device a "Ja" adds (empty for the base load).</summary>
public sealed record MeterFinding(
    string Kind, string CatalogId, string Question, string Evidence, double KwhPerYear, bool AlreadyKnown);

/// <summary>
/// "Det tyder jeres måler på" (user 2026-12-01): what the household's own hourly meter data points at - rules only, no AI
/// per reading. It comes AFTER the machine photos, so devices the household already has are marked known ("Det passer med
/// jeres elbil") and only the rest is asked as Ja/Nej ("Det ligner en elbil – har I en?"). Never says it is sure.
/// What it can NOT see (and does not try): fridge vs freezer, tv, router, washing vs dishwasher.
/// Needs at least 7 whole days of hours.
/// </summary>
public static class MeterDetective
{
    public const int MinDays = 7;
    /// <summary>An hour at or above this is a car charging (or a sauna) - no ordinary house draws 6 kW for a whole hour.</summary>
    public const double CarHourKwh = 6.0;
    /// <summary>A fixed daily block: this much above the base load, at the same hour, on most days.</summary>
    public const double BlockKwh = 1.5;
    public const double BlockShareOfDays = 0.7;

    public static IReadOnlyList<MeterFinding> Find(IReadOnlyDictionary<DateTime, double> hours, HouseholdData household)
    {
        var days = hours.GroupBy(h => DateOnly.FromDateTime(h.Key)).Where(g => g.Count() >= 20).ToList();
        if (days.Count < MinDays) return [];
        var result = new List<MeterFinding>();

        // 1. Base load: the typical quietest night hour (01-05) - what is ALWAYS on.
        var nightMins = days.Select(g => g.Where(h => h.Key.Hour is >= 1 and <= 5).Select(h => h.Value).DefaultIfEmpty(0).Min()).ToList();
        var baseKwh = Median(nightMins);
        result.Add(new MeterFinding("grundforbrug", "",
            // User 2026-12-03 "should be explained better": say what it IS (always on), how we know (the night), and that it runs by day too.
            $"Ca. {baseKwh * 1000:0} W er altid tændt hos jer",
            $"Om natten kl. 1–5, mens I sover, bruger huset stadig {baseKwh.ToString("0.00", System.Globalization.CultureInfo.GetCultureInfo("da-DK"))} kWh hver time. " +
            "Det er det, der aldrig slukker: køleskab og fryser, router, computere og tv på standby, pumper. " +
            "Det kører også om dagen – under alt det andet I bruger. Kort sagt: jeres grundforbrug.",
            Math.Round(baseKwh * 8760), AlreadyKnown: true));

        // 2. Elbil: hours of 6 kWh or more, mostly two or more in a row.
        var carHours = hours.Where(h => h.Value >= CarHourKwh).Select(h => h.Key).OrderBy(t => t).ToList();
        var sessions = Sessions(carHours);
        var weeks = Math.Max(1.0, days.Count / 7.0);
        if (sessions.Count(s => s.Count >= 2) / weeks >= 0.5)
        {
            var kwh = hours.Where(h => h.Value >= CarHourKwh).Sum(h => h.Value - baseKwh) * 365.0 / days.Count;
            var known = SetupDevices.Has(household, "elbil");
            result.Add(new MeterFinding("elbil", "elbil",
                known ? "Det passer med jeres elbil" : "Det ligner en elbil – har I en?",
                $"{sessions.Count} gange på {days.Count} dage trækker huset {CarHourKwh:0} kWh eller mere i timen, flere timer i træk. " +
                "Sådan ser en opladning ud.",
                Math.Round(kwh), known));
        }

        // 3. Elvandvarmer (or anything on a timer): a block above the base load at the same hour on most days.
        var blockHours = Enumerable.Range(0, 24)
            .Select(hour => (Hour: hour, Above: days.Select(g => g.FirstOrDefault(h => h.Key.Hour == hour).Value - baseKwh).ToList()))
            .Where(x => x.Above.Count(v => v >= BlockKwh && v < CarHourKwh) >= BlockShareOfDays * days.Count)
            .ToList();
        if (blockHours.Count is > 0 and <= 4)
        {
            var kwh = blockHours.Sum(b => Median(b.Above)) * 365;
            var known = SetupDevices.Has(household, "varmtvandsbeholder");
            var when = string.Join(", ", blockHours.Select(b => $"kl. {b.Hour:00}"));
            result.Add(new MeterFinding("vandvarmer", "varmtvandsbeholder",
                known ? "Det passer med jeres elvandvarmer" : "Det ligner en elvandvarmer på ur – har I en?",
                $"Næsten hver dag {when} bruger huset {BlockKwh:0.#} kWh eller mere oven i det faste. Noget tænder på et fast tidspunkt.",
                Math.Round(kwh), known));
        }

        // 4. Elvarme / varmepumpe: cold months use far more than warm ones (needs data from both seasons).
        var winter = days.Where(g => g.Key.Month is 12 or 1 or 2).Select(g => g.Sum(h => h.Value)).ToList();
        var summer = days.Where(g => g.Key.Month is 6 or 7 or 8).Select(g => g.Sum(h => h.Value)).ToList();
        if (winter.Count >= MinDays && summer.Count >= MinDays)
        {
            var w = winter.Average();
            var s = summer.Average();
            if (w >= s * 1.6 && w - s >= 8)
            {
                var known = SetupDevices.Has(household, "varmepumpe-vand") || SetupDevices.Has(household, "varmepumpe-luft-luft")
                            || SetupDevices.Has(household, "elradiator");
                result.Add(new MeterFinding("elvarme", "varmepumpe-vand",
                    known ? "Det passer med jeres varmepumpe/elvarme" : "Det ligner at I varmer huset op med strøm – varmepumpe eller elvarme?",
                    $"En vinterdag bruger I ca. {w:0} kWh, en sommerdag ca. {s:0} kWh. Forskellen følger kulden.",
                    Math.Round((w - s) * 150), known));   // ~150 heating days a year
            }
        }

        return result;
    }

    private static List<List<DateTime>> Sessions(List<DateTime> sortedHours)
    {
        var sessions = new List<List<DateTime>>();
        foreach (var h in sortedHours)
        {
            if (sessions.Count > 0 && h - sessions[^1][^1] <= TimeSpan.FromHours(1)) sessions[^1].Add(h);
            else sessions.Add([h]);
        }
        return sessions;
    }

    private static double Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
