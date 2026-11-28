namespace ITMartinSalg.Domain;

/// <summary>Mængderabat (user 2026-11-16: "a way to click on more than one type of product... 1, 5 for a price, 10 for a price, 20,
/// 50, 100" + "rabat" -> "Steps in %", "Count, no extra rabat"): any mix of things in one purchase - the more, the cheaper each.
/// The 3 kr Anders And and 5 kr VHS bins count towards the number, but their price is already the lowest: no rabat on them.
/// Worked out after the day's campaigns; a line that got a campaign keeps the better of the two.</summary>
public static class QuantityRabat
{
    public static IReadOnlyList<(int From, int Percent)> Steps => ITMartinVarer.Contracts.RabatRules.Steps;

    /// <summary>The kinds whose price is a fixed bin price (ShopDeals with one price per piece) - counted, never discounted.</summary>
    // The pack kinds (2026-11-28): 10 CDs are 100 kr - the pack IS the rabat.
    public static readonly string[] BinKinds = ITMartinVarer.Contracts.ShopDeals.Active.Where(d => d.EveryPrice).SelectMany(d => d.Kinds)
        .Append(ITMartinVarer.Contracts.Kinds.Vhs).Distinct().ToArray();

    public static int PercentFor(int count) => ITMartinVarer.Contracts.RabatRules.PercentFor(count);

    /// <summary>The next step after this many things: how many more, and the percent there - null at the top.</summary>
    public static (int More, int Percent)? Next(int count) => ITMartinVarer.Contracts.RabatRules.Next(count);

    public static string Words(int percent) => $"Mængderabat {percent} %";

    /// <summary>The basket with the rabat on every line that may have it (whole kroner, never under 1 kr).</summary>
    public static PricedBasket Apply(PricedBasket priced, IReadOnlyList<BasketLine> basket)
    {
        var percent = PercentFor(priced.Lines.Count);
        if (percent == 0) return priced;
        var kinds = basket.ToDictionary(b => b.ItemId, b => b.Kind);
        return new PricedBasket(priced.Lines.Select(l =>
        {
            if (BinKinds.Contains(kinds.GetValueOrDefault(l.ItemId) ?? "")) return l;
            var kr = Math.Max(1, (int)Math.Floor(l.ListKr * (100 - percent) / 100m));
            return kr < l.Kr ? l with { Kr = kr, Offer = Words(percent) } : l;
        }).ToList());
    }
}
