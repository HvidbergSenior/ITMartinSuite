namespace ITMartinVarer.Contracts;

/// <summary>Julekalenderen on bogshoppen.dk (user 2026-11-30: "yes a different offer each day... Like 24 different", "byg
/// julekalenderen"): 1-24 December one or more packs give more for the same 100 kr. Never above the normal price - the normal
/// pack stays the same, so it is a real offer (no price raised first). Offers are the same size all month, so nobody gains by
/// waiting. Outside 1-24 December every pack is its normal self.</summary>
public static class JulCalendar
{
    public sealed record DayOffer(int Day, string Text, IReadOnlyDictionary<string, int> Counts);

    private static DayOffer One(int day, ShopDeal d, int count) =>
        new(day, $"{Plural(d)} – {count} stk. for {d.Steps[0].Kr} kr.", new Dictionary<string, int> { [d.Name] = count });

    // The offer as the user wrote it (2026-12-01): "CD'er – 13 stk. for 100 kr."
    private static string Plural(ShopDeal d) => d.Group == "CD" ? "CD'er" : d.Group;

    private static DayOffer Many(int day, string text, params (ShopDeal Deal, int Count)[] deals) =>
        new(day, text, deals.ToDictionary(x => x.Deal.Name, x => x.Count));

    private static DayOffer Extra(int day, string text, int extra) =>
        new(day, text, ShopDeals.Active.Where(d => d.EveryPrice).ToDictionary(d => d.Name, d => d.Steps[0].Count + extra));

    public static readonly IReadOnlyList<DayOffer> Days =
    [
        One(1, ShopDeals.CdPerPiece, 13),
        One(2, ShopDeals.BookPack, 4),
        One(3, ShopDeals.PerPiece, 30),
        One(4, ShopDeals.FilmPack, 13),
        One(5, ShopDeals.JumboPack, 7),
        One(6, ShopDeals.BladePack, 13),
        One(7, ShopDeals.SeasonPack, 5),
        One(8, ShopDeals.SpilPack, 4),
        One(9, ShopDeals.BookPlusPack, 3),
        One(10, ShopDeals.PerPiece, 30),
        One(11, ShopDeals.FilmPack, 13),
        One(12, ShopDeals.BladePack, 13),
        One(13, ShopDeals.SeasonPack, 5),
        One(14, ShopDeals.SpilPack, 4),
        One(15, ShopDeals.CdPerPiece, 13),
        One(16, ShopDeals.BookPlusPack, 3),
        One(17, ShopDeals.BookPack, 4),
        One(18, ShopDeals.SeasonPack, 5),
        One(19, ShopDeals.JumboPack, 7),
        One(20, ShopDeals.SpilPack, 4),
        Many(21, "Film og sæsoner: 1 ekstra gratis i hver pakke", (ShopDeals.FilmPack, 11), (ShopDeals.SeasonPack, 5)),
        Many(22, "Blade og Anders And: 1 ekstra gratis i hver pakke", (ShopDeals.BladePack, 11), (ShopDeals.PerPiece, 26)),
        Extra(23, "Alle pakker: 1 ekstra gratis", 1),
        Extra(24, "Juleaften: alle pakker 2 ekstra gratis", 2),
    ];

    /// <summary>"Kun i dag, tirsdag 1. december" - the offer belongs to the date (user 2026-12-01: "more obvious that this ... is because
    /// of the date").</summary>
    public static string OnlyToday(DateTime day) => $"Kun i dag, {day.ToString("dddd d. MMMM", new System.Globalization.CultureInfo("da-DK"))}";

    /// <summary>Today's offer, or null outside 1-24 December.</summary>
    public static DayOffer? Today(DateTime day) => day.Month == 12 && day.Day is >= 1 and <= 24 ? Days[day.Day - 1] : null;

    /// <summary>How many things the pack holds for its price today (the offer's count, else the normal one).</summary>
    public static int Count(ShopDeal deal, DateTime day) =>
        Today(day)?.Counts.TryGetValue(deal.Name, out var n) == true ? n : deal.Steps[0].Count;

    /// <summary>The pack is on offer today.</summary>
    public static bool OnOffer(ShopDeal deal, DateTime day) => Count(deal, day) != deal.Steps[0].Count;

    /// <summary>One piece today (100 kr / count, whole kroner, at least 1).</summary>
    public static int PieceKr(ShopDeal deal, DateTime day) => Math.Max(1, deal.Steps[0].Kr / Count(deal, day));
}

/// <summary>What a pile of pieces from one 100 kr pack costs on a given day (2026-12-01): full packs at the pack price, the rest at the
/// piece price - the same on bogshoppen.dk (Din pakke) and in Salg (a reservation recalculated when a thing is taken out).</summary>
public static class PackPricing
{
    public static int Kr(ShopDeal deal, int pieces, DateTime day)
    {
        if (pieces <= 0) return 0;
        var size = JulCalendar.Count(deal, day);
        return pieces / size * deal.Steps[0].Kr + pieces % size * JulCalendar.PieceKr(deal, day);
    }

    /// <summary>Pieces needed to fill the last pack (0 = it is full).</summary>
    public static int Missing(ShopDeal deal, int pieces, DateTime day)
    {
        var size = JulCalendar.Count(deal, day);
        return pieces % size == 0 ? 0 : size - pieces % size;
    }
}
