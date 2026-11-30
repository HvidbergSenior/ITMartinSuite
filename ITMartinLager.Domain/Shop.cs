namespace ITMartinLager.Domain;

// What Lager tells Salg (2026-10-21 split - before, the whole shop lived here): which things are for sale, the mark
// buyers see, and the proof for the price promise. Lager owns the stock, so these rules stay here; the Køb nu price,
// the day offers, the orders and the payment are Salg's.
public static class Shop
{
    /// <summary>For sale: in stock or til salg, not on an auction, not sold, copies left, a title, and not unsure - an unsure
    /// reading waits for a person (user 2026-10-31, "Demo pc-spil · Anders And & Co." was a cover headline read at 0.4).
    /// Without a price it is in its own category (ShopDeals.NoPrice, user 2026-10-31: "No pricing yet. We are investigating").
    /// Exception: an unsure blad in the Blade deal is shown (user 2026-10-31 yes - the name hardly matters in a 10 for 100 bin).</summary>
    /// Since 2026-10-31 evening the unsure ones are shown too, in their own category ShopDeals.Unsure without a price
    /// (user: "there are only 461 products?" -> "show them in one category").
    public static bool Listed(Item i) => ForSale(i);

    /// <summary>The AI was unsure what it is - shown under ShopDeals.UnsureName, never with a price.</summary>
    public static bool Unsure(Item i) => i.Confidence < Pricing.MinConfidence;

    /// <summary>In stock or til salg, copies left, a title - sure or not (what DealFor looks at).</summary>
    public static bool ForSale(Item i) =>
        (i.Status == Statuses.Lager || i.Status == Statuses.TilSalg) && i.Quantity > 0 && i.Title.Trim() != "";

    /// <summary>The mark buyers see in the marketplace: "🏆 GULD", "🥈 SØLV", "🥉 BRONZE" (its own valued price, or the
    /// gold list) - never "Måske", that is for us.</summary>
    public static string Badge(IReadOnlyList<GoldEntry> gold, Item i)
    {
        var note = Gold.Interesting(gold, i.Kind, i.Title, i.Series, i.Number, i.Year, i.Price ?? i.PriceHint, own: FixedPrice.OwnText(i));
        var badge = note is null || Gold.Rank(note) > Gold.LastShownRank ? "" : note.Split(" – ")[0];
        // Marked rare by a person (Item.Rare): always a mark, so the shop says "Sjælden – vi vurderer prisen" until it is priced.
        return badge == "" && i.Rare ? RareBadge : badge;
    }

    /// <summary>The mark of a thing a person marked rare (Item.Rare) and that has no gold-list mark of its own.</summary>
    public const string RareBadge = "💎 SJÆLDEN";

    /// <summary>The proof for the price promise: the cheapest listing per site, exact matches only, cheapest first.</summary>
    public static List<PriceFind> Proof(IEnumerable<PriceFind> finds, int max = 6) =>
        Shown(finds).Where(f => !f.Similar && f.Kr > 0 && f.Url.StartsWith("http"))
            .GroupBy(f => (f.Source, f.IsNew))
            .Select(g => g.OrderBy(f => f.Kr).First())
            .OrderBy(f => f.IsNew).ThenBy(f => f.Kr)
            .Take(max).ToList();

    /// <summary>The one link shown on every product (user 2026-10-31: "there need to be a reference to something on all
    /// products"): the cheapest exact listing, used first - what our price is set under; else one "magen til". Never eBay
    /// (user 2026-10-29: "Dont use ebay at all"). Our price is set UNDER the other sites, so the reference is the cheapest listing at or above our price (2026-10-31:
    /// "25 kr - lignende koster 1 kr" worked against us); listings under MinReferenceKr are start bids or junk.</summary>
    public static ShopProof? Reference(IEnumerable<PriceFind> finds, decimal? ourKr = null, bool likeNew = false, bool ads = false)
    {
        // A season / box set (2026-11-21): its price comes from the ads, so the ad is its reference.
        if (ads && finds.Where(f => !f.Similar && !f.IsNew && Pricing.ClassifiedAds.Contains(f.Source) && f.Kr >= Math.Max(MinReferenceKr, ourKr ?? 0) && f.Url.StartsWith("http"))
                .OrderBy(f => f.Kr).FirstOrDefault() is { } ad) return ProofView(ad);
        // A book as new: the proof is the new shop's price and link (2026-11-16, "compared to Bog og Ide with link and price").
        if (likeNew && finds.Where(f => f.IsNew && !f.Similar && Pricing.DanishNewShops.Contains(f.Source) && f.Kr >= (ourKr ?? 0) && f.Url.StartsWith("http"))
                .OrderBy(f => f.Kr).FirstOrDefault() is { } shop) return ProofView(shop);
        var real = Shown(finds).Where(f => f.Kr >= MinReferenceKr && f.Kr >= (ourKr ?? 0) && f.Url.StartsWith("http")).ToList();
        var best = real.Where(f => !f.Similar).OrderBy(f => f.IsNew).ThenBy(f => f.Kr).FirstOrDefault()
            ?? real.Where(f => f.Similar).OrderBy(f => f.IsNew).ThenBy(f => f.Kr).FirstOrDefault();
        return best is null ? null : ProofView(best);
    }

    public const int MinReferenceKr = 5;

    /// <summary>The new price at a Danish new shop (Bog &amp; idé, Fantask), new or used (user 2026-11-21: "a reference should also be
    /// Bog og Ide ... when you are about to buy it can find similar on my site", "well also if it is used"): the cheapest exact
    /// new copy with a link, or null.</summary>
    public static ShopProof? NewReference(IEnumerable<PriceFind> finds) =>
        finds.Where(f => f.IsNew && !f.Similar && Pricing.DanishNewShops.Contains(f.Source) && f.Kr >= MinReferenceKr && f.Url.StartsWith("http"))
            .OrderBy(f => f.Kr).FirstOrDefault() is { } f ? ProofView(f) : null;

    /// <summary>The links a buyer may see (user 2026-11-04: "links to too high prices like Ebay should just be hided"): never eBay
    /// or Discogs (shops' asking prices, never part of our price - Pricing.NotForNormal), and never a listing over 2x the normal
    /// price of the used listings. Lager itself still shows every link.</summary>
    public static List<PriceFind> Shown(IEnumerable<PriceFind> finds)
    {
        var list = finds.Where(f => !Pricing.NotForNormal.Contains(f.Source, StringComparer.OrdinalIgnoreCase)).ToList();
        var normal = Pricing.NormalDanishFirst(list.Where(f => !f.Similar && !f.IsNew && f.Kr > 0).Select(f => (f.Source, f.Kr)).ToList());
        return normal is { } n ? list.Where(f => f.Kr <= n * TooHighFactor).ToList() : list;
    }

    public const int TooHighFactor = 2;

    /// <summary>Which deal it is sold in (ShopDeals, user 2026-10-31), or "": gold, silver and bronze never - they are sold
    /// one by one ("Impiortant to know if some of them are interesting... If not then..."); an unsure reading never - a
    /// person checks it first ("low confidence should be manual investigation"); no price, or priced at or under the deal's
    /// MaxSingleKr = the deal of its kind (Blade, Bøger, DVD, VHS, CD); dearer things and other kinds keep their own price.
    /// An unsure blad goes straight in the Blade deal (user 2026-10-31 yes), whatever its read price.
    /// Deals = ShopDeals.Active unless given (none in use since 2026-10-31).</summary>
    public static string DealFor(Item i, IReadOnlyList<GoldEntry> gold, IReadOnlyList<ShopDeal>? deals = null)
    {
        deals ??= ShopDeals.Active;
        var deal = ShopDeals.For(i.Kind, i.Series, deals);
        // ONLY PACKAGES (user 2026-11-30: "NO NEED FOR PRICES ACTUALLY? ONLY PACKAGES", chose "All into packs"): everything with a
        // pack is in it - rare, gold/silver/bronze, season boxes and dear ones too. Books priced 30 kr+ go in Gode bøger (2 for 100).
        // A TV season is in its own pack, 4 for 100 kr (2026-11-30).
        if (deal == ShopDeals.FilmPack && deals.Contains(ShopDeals.SeasonPack) && Films.IsSeason(i.Kind, i.Title)) return ShopDeals.SeasonPack.Name;
        if (deal is { EveryPrice: true })
            return deal == ShopDeals.BookPack && deals.Contains(ShopDeals.BookPlusPack) && i.Confidence >= Pricing.MinConfidence
                && (i.Price ?? i.PriceHint) is { } plusKr && plusKr >= ShopDeals.BookPlusFromKr ? ShopDeals.BookPlusPack.Name : deal.Name;
        // Marked rare by a person (Item.Rare, 2026-11-16): sold one by one, never in a deal.
        if (i.Rare) return "";
        // A season/box set is not a single DVD (user 2026-11-28: "DVD box sets are not single dvds") - never in the 10 for 100 pack.
        if (deal == ShopDeals.FilmPack && Films.IsSeason(i.Kind, i.Title)) return "";
        // A sure book priced 30-74 kr is in the 2 for 100 pack (2026-11-28, "books are average 50 kr") - before the marks, which
        // start at 50 kr; 75 kr+ keeps its own price (interesting).
        if (deal == ShopDeals.BookPack && deals.Contains(ShopDeals.BookPlusPack) && i.Confidence >= Pricing.MinConfidence
            && (i.Price ?? i.PriceHint) is { } bookKr && bookKr >= ShopDeals.BookPlusFromKr && bookKr < ShopDeals.BookPlusPack.OwnFromKr)
            return ShopDeals.BookPlusPack.Name;
        // An unsure reading's price says nothing (a Platin mark from it would lift it out of the 3 kr bin).
        if (deal is { EveryPrice: true } && i.Confidence < Pricing.MinConfidence) return deal.Name;
        if (Badge(gold, i) != "") return "";
        // A fixed price per piece (ShopDeals.PerPiece, 2026-11-02): every one that is not rare - unless it is a sure reading
        // whose exact copies cost OwnFromKr or more (then its own price, and it is on the page).
        if (deal is { EveryPrice: true })
            return deal.OwnFromKr is { } own && i.Confidence >= Pricing.MinConfidence && (i.Price ?? i.PriceHint) >= own ? "" : deal.Name;
        if (i.Confidence < Pricing.MinConfidence) return deals.Contains(ShopDeals.Blade) && ShopDeals.Blade.Kinds.Contains(i.Kind) ? ShopDeals.Blade.Name : "";
        if (deal is null) return "";
        var kr = i.Price ?? i.PriceHint;
        if (kr is > 0) return kr <= deal.MaxSingleKr ? deal.Name : "";
        return i.PricesAt is null ? "" : deal.Name;   // no price: once searched (not yet = wait for the hunter)
    }

    /// <summary>The normal price per main category when the price hunter found nothing (user 2026-11-02, "what about products
    /// without price?"; per category since 2026-11-03: "I need to have some kind of price on ordinary products for each categroy",
    /// chose the suggested set): only for a sure reading that has been searched. Lager still says "Ingen pris fundet"; the shop
    /// shows this price. Anders And-blade are not here - they are the 3 kr bin.</summary>
    public static readonly IReadOnlyDictionary<string, int> StandardKr = new Dictionary<string, int>
    {
        [ProductTypes.Boeger] = 20, [ProductTypes.Tegneserier] = 25, [ProductTypes.Serieblade] = 10, [ProductTypes.GamleBlade] = 15,
        [ProductTypes.Jumbo] = 20, [ProductTypes.Superhelte] = 15, [ProductTypes.Film] = 20, [ProductTypes.Musik] = 20,
        [ProductTypes.Computerspil] = 40, [ProductTypes.Braetspil] = 50, [ProductTypes.Rollespil] = 50, [ProductTypes.Magic] = 2,
        [ProductTypes.Andet] = 20,
    };

    /// <summary>The standard price per kind, before the category's (user 2026-11-16 "ja til priserne", from the median of the
    /// price suggestions in Lager): a CD is not a record, a DVD is not a VHS. A kind not here falls back to StandardKr.</summary>
    public static readonly IReadOnlyDictionary<string, int> StandardKrByKind = new Dictionary<string, int>
    {
        [Kinds.Cd] = 15, [Kinds.Dvd] = 20, [Kinds.Vinyl] = 20, [Kinds.Vhs] = 5, [Kinds.BluRay] = 25,
        [Kinds.Bog] = 25, [Kinds.Tegneserie] = 25, [Kinds.Superhelte] = 40, [Kinds.Jumbobog] = 20,
    };

    /// <summary>The standard kr for a kind and category: the kind's own, else the category's, else null.</summary>
    /// <summary>A season box when the price search found nothing (user 2026-11-28: "30 kr").</summary>
    public const int SeasonKr = 30;

    /// <summary>The standard kr for this thing: a season box SeasonKr, else its kind's/category's.</summary>
    public static int? StandardFor(Item i) => Films.IsSeason(i.Kind, i.Title) ? SeasonKr : StandardFor(i.Kind, i.Category);

    public static int? StandardFor(string kind, string category) =>
        StandardKrByKind.TryGetValue(kind, out var k) ? k : StandardKr.TryGetValue(category, out var c) ? c : null;

    /// <summary>The standard price for this thing, or null (own price, rare = a person prices it, unsure, not searched yet, an Anders And-blad, or no standard).</summary>
    public static int? Standard(Item i) =>
        i.Price is > 0 || i.Rare || i.PriceHint is > 0 || i.PricesAt is null || i.Confidence < Pricing.MinConfidence || i.Kind == Kinds.AndersAnd ? null
            : StandardFor(i.Kind, i.Category);

    /// <summary>A thing for sale as Salg gets it.</summary>
    public static StockItem View(Item i, IReadOnlyList<GoldEntry> gold, ShopProof? reference = null, ShopProof? newReference = null) =>
        new(i.Id, i.Kind, i.Line(), i.Title, i.Interest, i.Condition, i.Year, i.Quantity, i.Usage,
            i.Price is > 0 ? (int)Math.Round(i.Price.Value) : null, i.PriceHint is > 0 ? (int)Math.Round(i.PriceHint.Value) : Standard(i),
            i.Confidence, i.ShopPhotoProblem == "", Badge(gold, i), i.Box?.IsTest == true, reference, i.Deal, i.Seller,
            i.ShopPhotoProblem == "" ? 1 + i.MorePhotos : 0, newReference);

    public static ShopProof ProofView(PriceFind f) => new(f.Source, f.Kr, f.Original, f.Url, f.IsNew);
}

/// <summary>A sale from Salg that Lager has booked (its Ref = Salg's order token), so the same sale sent twice takes the
/// copies out only once.</summary>
public sealed class SaleBooking
{
    public int Id { get; set; }
    public string Ref { get; set; } = "";
    public DateTime BookedAt { get; set; } = DateTime.UtcNow;
}
