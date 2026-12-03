namespace ITMartinElPriser.Domain;

// "Find dit elselskab" in the free app (user 2026-12-03: "a way to use the free app to find out which elselskab you need";
// "live i gratis"). Neutral: every private product with a variable price that elpris.dk (Forsyningstilsynet) lists for the
// grid area, ranked by what the elselskab's OWN part costs a year - the power, the grid tariff and the taxes are the same
// whoever you buy from. Short intro offers and numbers that cannot be right are left out (SupplierProduct.FitsFor).

/// <param name="Top">The cheapest few, cheapest first.</param>
/// <param name="MedianKr">The middle product's yearly cost - "what a typical elselskab takes".</param>
/// <param name="Count">How many products were compared.</param>
public sealed record SupplierRanking(double Kwh, List<SupplierProduct> Top, double MedianKr, int Count)
{
    public SupplierProduct Cheapest => Top[0];
    public double CheapestKr => Cheapest.YearlyKr(Kwh);
}

/// <summary>A real case to show the difference (user 2026-12-03: "Just the real life example"): one household's real bill,
/// shown without the company's name.</summary>
public sealed record RealBillExample(double Kwh, double CheapestKr, double BillKr)
{
    public double DifferenceKr => BillKr - CheapestKr;
}

public static class SupplierChoice
{
    /// <summary>Fewer comparable products than this = no answer (the list did not load properly).</summary>
    public const int MinProducts = 5;
    public const int TopCount = 3;
    public const double MinKwh = 100, MaxKwh = 50000;

    /// <summary>Martin's own family bill (NRGi Time, Oct 2026: 256.7 kWh, mark-up 7.20 øre/kWh and 23.20 kr/month, both ex VAT).
    /// User 2026-12-03: "this should be the example from myself" - shown as his own, the company not named.</summary>
    public const double ExampleBillMarkupKrPerKwh = 0.072;
    public const double ExampleBillSubscriptionMonthly = 23.2;
    public const double ExampleKwh = 3100;   // 256.7 kWh x 12, rounded

    public static SupplierRanking? Rank(IEnumerable<SupplierProduct> all, double kwh)
    {
        if (kwh is < MinKwh or > MaxKwh) return null;
        var list = all.Where(p => !p.Fixed && p.FitsFor(kwh)).OrderBy(p => p.YearlyKr(kwh)).ToList();
        if (list.Count < MinProducts) return null;
        var costs = list.Select(p => p.YearlyKr(kwh)).ToList();
        var median = costs.Count % 2 == 1 ? costs[costs.Count / 2] : (costs[costs.Count / 2 - 1] + costs[costs.Count / 2]) / 2;
        return new SupplierRanking(kwh, list.Take(TopCount).ToList(), median, list.Count);
    }

    /// <summary>The real bill next to today's cheapest at the family's yearly use. Null = the list did not load.</summary>
    public static RealBillExample? Example(IEnumerable<SupplierProduct> all)
    {
        if (Rank(all, ExampleKwh) is not { } r) return null;
        var bill = (ExampleBillMarkupKrPerKwh * ExampleKwh + ExampleBillSubscriptionMonthly * 12) * SupplierProduct.Vat;
        return new RealBillExample(ExampleKwh, r.CheapestKr, bill);
    }

    /// <summary>elpris.dk writes some names without spaces ("VindstødA/S", "NordiskEnergi", "UngstromApS").
    /// A name that already has spaces is left alone.</summary>
    public static string TidyCompany(string name)
    {
        name = (name ?? "").Trim();
        if (name.Contains(' ')) return name;
        var aps = name.EndsWith("ApS") && name.Length > 3;   // "ApS" itself must not become "Ap S"
        if (aps) name = name[..^3];
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1])) sb.Append(' ');
            sb.Append(name[i]);
        }
        if (aps) sb.Append(" ApS");
        return sb.ToString();
    }

    /// <summary>elpris.dk publishes one product file per grid area; the area number from the grid company's name.
    /// Unknown = null, and the catalogue uses its default area (the products barely differ between areas).</summary>
    public static string? GridAreaFor(string gridName)
    {
        var n = (gridName ?? "").ToLowerInvariant();
        return n.Contains("konstant") ? "151"
            : n.Contains("n1") ? "131"
            : n.Contains("radius") ? "791"
            : n.Contains("nord energi") ? "031"
            : n.Contains("trefor") || n.Contains("tre-for") ? "244"
            : null;
    }
}
