using ITMartinElPriser.Domain;

namespace ITMartinMinElbil.Domain;

/// <summary>Where the car sleeps - decides the place most of the kWh go to.</summary>
public enum Parking
{
    /// <summary>Own driveway/carport with a charging box already.</summary>
    EgenPladsMedBoks,
    /// <summary>Own driveway/carport, no box yet - only products that bring a box can charge at home.</summary>
    EgenPladsUdenBoks,
    /// <summary>The housing association's chargers (operator + kr/kWh).</summary>
    Forening,
    /// <summary>Street parking - everything on public chargers.</summary>
    IngenFastPlads,
}

/// <summary>What you HAVE and what you NEED - everything the comparison asks. kWh are from the socket (what you pay for).</summary>
public sealed record Needs(
    int KmPerYear,
    double KwhPer100Km,
    int FastSharePct,
    bool PlugInHybrid,
    Parking Parking,
    double HomeKrPerKwh,
    string ForeningOperator,
    double ForeningKrPerKwh,
    int WorkSharePct = 0,
    double WorkKrPerKwh = 0)
{
    public const int MinKm = 1000, MaxKm = 100_000;

    /// <summary>Sane bounds, so a typo (150000 km, 3 kWh/100 km) never gives a silly answer.</summary>
    public Needs Clamped() => this with
    {
        KmPerYear = Math.Clamp(KmPerYear, MinKm, MaxKm),
        KwhPer100Km = Math.Clamp(KwhPer100Km, 8, 40),
        FastSharePct = Math.Clamp(FastSharePct, 0, 100),
        WorkSharePct = Math.Clamp(WorkSharePct, 0, 100 - Math.Clamp(FastSharePct, 0, 100)),
        HomeKrPerKwh = Math.Clamp(HomeKrPerKwh, 0, 10),
        ForeningKrPerKwh = Math.Clamp(ForeningKrPerKwh, 0, 10),
        WorkKrPerKwh = Math.Clamp(WorkKrPerKwh, 0, 10),
    };

    public double KwhPerYear => KmPerYear * KwhPer100Km / 100.0;

    /// <summary>The place that is not lyn and not work.</summary>
    public ChargeSpot MainSpot => Parking switch
    {
        Parking.EgenPladsMedBoks or Parking.EgenPladsUdenBoks => ChargeSpot.Hjem,
        Parking.Forening => ChargeSpot.Forening,
        _ => ChargeSpot.Offentlig,
    };

    /// <summary>The same person in ElPriser's monthly profile, so the existing calculator prices it.</summary>
    public ChargeProfile ToProfile()
    {
        var n = Clamped();
        var main = Math.Max(0, 100 - n.FastSharePct - n.WorkSharePct);
        var share = Enum.GetValues<ChargeSpot>().ToDictionary(s => s, _ => 0.0);
        share[ChargeSpot.Lyn] = n.FastSharePct;
        share[ChargeSpot.Arbejde] = n.WorkSharePct;
        share[n.MainSpot] += main;
        return new ChargeProfile
        {
            KwhPerMonth = n.KwhPerYear / 12.0,
            SharePct = share,
            HasHomeBox = n.Parking == Parking.EgenPladsMedBoks,
            HomeKrPerKwh = n.HomeKrPerKwh,
            ForeningOperator = n.ForeningOperator,
            ForeningKrPerKwh = n.ForeningKrPerKwh,
            ArbejdeKrPerKwh = n.WorkKrPerKwh,
            PlugInHybrid = n.PlugInHybrid,
        };
    }
}

/// <summary>One subscription (or none) priced for a whole year for this person.</summary>
public sealed record YearOption(
    string Id,
    string Title,
    string Company,
    string Kind,
    double PerYear,
    double FeePerYear,
    double OneOff,
    double KrPerKwh,
    double KrPer100Km,
    IReadOnlyList<SpotCost> Lines,
    string Note,
    string? Source,
    DateOnly? Checked,
    bool CheckPrice,
    bool GivesBox,
    string? Problem)
{
    /// <summary>What the first year costs incl. installation/box - the number the list is sorted by.</summary>
    public double FirstYear => PerYear + OneOff;
}

/// <summary>From this km per year (to the next one) this option is the cheapest.</summary>
public sealed record KmBand(int FromKm, int ToKm, string Id, string Title);

public sealed record SubscriptionResult(
    Needs Needs,
    double KwhPerYear,
    IReadOnlyList<YearOption> Options,
    IReadOnlyList<KmBand> Bands)
{
    public YearOption? Best => Options.FirstOrDefault(o => o.Problem is null);
    /// <summary>How much the best saves against charging without any subscription (null when that is not possible).</summary>
    public double? SavedVsNone =>
        Best is { } b && Options.FirstOrDefault(o => o.Id == SubscriptionCheck.NoneId && o.Problem is null) is { } none
            ? none.FirstYear - b.FirstYear : null;
}

/// <summary>
/// "Gennemskue et abonnement" - instead of calling the companies: every product in ChargeCatalog priced for YOUR year,
/// cheapest first year first, and the km where the cheapest one changes. Prices older than <see cref="MaxPriceAgeDays"/>
/// or marked unverified are flagged, never hidden - the user decides.
/// </summary>
public static class SubscriptionCheck
{
    public const string NoneId = "ingen";
    public const int MaxPriceAgeDays = 60;

    public static SubscriptionResult Compare(Needs needs, DateOnly today, IEnumerable<ChargeProduct>? products = null)
    {
        var n = needs.Clamped();
        var list = products?.ToList() ?? ChargeCatalog.Products.ToList();
        var options = Price(n, today, list);
        return new(n, n.KwhPerYear, options, Bands(n, today, list));
    }

    public static bool IsOld(DateOnly checkedOn, DateOnly today) => today.DayNumber - checkedOn.DayNumber > MaxPriceAgeDays;

    private static List<YearOption> Price(Needs n, DateOnly today, IReadOnlyList<ChargeProduct> products)
    {
        var kwhYear = n.KwhPerYear;
        return ChargeComparer.Compare(n.ToProfile(), products)
            .Select(o =>
            {
                var p = o.Product;
                var perYear = o.MonthlyKr * 12;
                var note = p?.Note ?? NoneNote(n);
                if (p is { ProvidesHomeBox: true } && n.Parking == Parking.EgenPladsMedBoks)
                    note = "Du har allerede en ladeboks – denne giver dig en ny. " + note;
                return new YearOption(
                    o.Id, o.Title, o.Company, p?.Kind ?? "Ingen",
                    perYear, o.FeeKr * 12, o.OneOff,
                    kwhYear > 0 ? perYear / kwhYear : 0,
                    n.KmPerYear > 0 ? perYear / n.KmPerYear * 100 : 0,
                    o.Lines.Select(l => l with { Kwh = l.Kwh * 12, Kr = l.Kr * 12, PaidVia = YearVia(l) }).ToList(),
                    note, p?.Source, p?.Checked,
                    p is not null && (p.Unverified || IsOld(p.Checked, today)),
                    p?.ProvidesHomeBox ?? false,
                    // A box needs your own parking space - for association/street parking it is only a fee.
                    p is { ProvidesHomeBox: true } && n.MainSpot != ChargeSpot.Hjem ? "kræver din egen p-plads til ladeboksen" : o.Problem);
            })
            .OrderBy(o => o.Problem is null ? 0 : 1)
            .ThenBy(o => o.FirstYear)
            .ToList();
    }

    /// <summary>ElPriser writes the included kWh per MONTH ("(214 kWh inkl.)") - wrong in a yearly table, so say it in words.</summary>
    private static string YearVia(SpotCost l) =>
        System.Text.RegularExpressions.Regex.Replace(l.PaidVia, @" \(\d+ kWh inkl\.\)",
            l.Kr < 0.5 ? " (inkl. i abonnementet)" : " (delvis inkl. i abonnementet)");

    private static string NoneNote(Needs n) => n.Parking switch
    {
        Parking.EgenPladsMedBoks => "Din egen boks og din egen elaftale hjemme, betal pr. kWh ude. Intet fast beløb.",
        Parking.Forening => "Foreningens pris pr. kWh, betal pr. kWh ude. Intet fast beløb.",
        Parking.IngenFastPlads => "Betal pr. kWh med en app på de offentlige ladere. Intet fast beløb.",
        _ => "Betal pr. kWh. Kræver en ladeboks for at lade hjemme.",
    };

    /// <summary>Walks km from 2.000 to 60.000 and notes where the cheapest option (first year) changes.</summary>
    private static List<KmBand> Bands(Needs n, DateOnly today, IReadOnlyList<ChargeProduct> products)
    {
        const int from = 2000, to = 60_000, step = 500;
        var bands = new List<KmBand>();
        for (var km = from; km <= to; km += step)
        {
            var best = Price(n with { KmPerYear = km }, today, products).FirstOrDefault(o => o.Problem is null);
            if (best is null) continue;
            if (bands.Count > 0 && bands[^1].Id == best.Id)
                bands[^1] = bands[^1] with { ToKm = km };
            else
                bands.Add(new(km, km, best.Id, best.Title));
        }
        return bands;
    }
}
