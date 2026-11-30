using System.Text.RegularExpressions;

namespace ITMartinLager.Domain;

// The gold list (user 2026-10-12: "Most valued Anders And. Most valued Jumbobøger etc... Maybe even 50 in each category
// ... so that if one match it will say... GOLD"). Per category, the dearest single issues for sale right now, read
// off the sites' "dearest first" lists. Whole collections, lots and placeholder prices are left out - a gold entry is
// one issue (a number and/or a year), so a registered item can be matched against it.
// ByTitle (2026-10-20, user: "I want bronze, silver, gold on ever producttype"): books, films, music and Magic cards
// are one title, not a numbered issue - an entry is the listing's own title, and an item matches when its title's words
// are all in it.
public sealed record GoldCategory(string Kind, string Name, string Query, string[] MustHave, bool NeedsNumber, bool ByTitle = false)
{
    public string Type => ProductTypes.For(Kind);
}

public sealed class GoldEntry
{
    public int Id { get; set; }
    public string Category { get; set; } = "";   // GoldCategory.Name
    public string Kind { get; set; } = "";
    public string Number { get; set; } = "";
    public int? Year { get; set; }
    public string Name { get; set; } = "";       // the dearest listing's own title, so a wrong reading can be seen
    public int Kr { get; set; }                  // the middle of the listings for this issue (one dreamer is not gold)
    public int Listings { get; set; }
    public string Source { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime SeenAt { get; set; } = DateTime.UtcNow;

    public string Issue => string.Join(" ", new[] { Number != "" ? "nr. " + Number : "", Year?.ToString() ?? "" }.Where(s => s != ""));
    public string Tier => Gold.TierOf(Kr);
    /// <summary>"🥈 SØLV" - with a sign and a word, never colour alone.</summary>
    public string Badge => Gold.BadgeOf(Tier);
}

public static partial class Gold
{
    // Three tiers by price (user 2026-10-12: "what about a silver as well? Like not the highest price but valuable...
    // And the bronze. Interesting"). By kroner, not by rank in the category - the dearest Fantomet at 400 kr is silver,
    // not gold. Up to 50 per tier per category.
    // A fourth, wider tier (user 2026-11-02: "make them a bit wider so platinum will be 50-99"): from PlatinFrom up to bronze.
    // The gold LIST still only keeps 100 kr and up; platinum comes from a thing's own price.
    // The top tier (user 2026-11-15: "Maybe a category that is called SUPER DIAMOND!!"): 5000 kr and up.
    public const int SuperFrom = 5000, GoldFrom = 500, SilverFrom = 200, BronzeFrom = 100, PlatinFrom = 50;
    public const string SuperTier = "Super diamant", GoldTier = "Guld", SilverTier = "Sølv", BronzeTier = "Bronze", PlatinTier = "Platin";

    // The list must be trustworthy (user 2026-11-15: "but the prices are very high?" - 1381 of 1489 entries were ONE ad, among them
    // "Over 192 LP'er", "9500 dvd", a Børge Mogensen chair and "gratis vurdering"): an issue or title counts only when at least
    // MinListings ads ask for it - one person's dream price never decides.
    public const int MinListings = 2;
    public static bool Trusted(GoldEntry e) => e.Listings >= MinListings && !Junk(e.Name);
    // Expanded 2026-10-31 (user: "expand gold list and silver and bronze?"): 100 per tier.
    public const int PerCategory = 300;
    public const int PerTier = 100;

    public static string TierOf(int kr) => kr >= SuperFrom ? SuperTier : kr >= GoldFrom ? GoldTier : kr >= SilverFrom ? SilverTier : kr >= BronzeFrom ? BronzeTier : PlatinTier;
    public static string BadgeOf(string tier) => tier switch { SuperTier => "💠 SUPER DIAMANT", GoldTier => "🏆 GULD", SilverTier => "🥈 SØLV", BronzeTier => "🥉 BRONZE", _ => "💎 PLATIN" };

    // Collectors' demand (Discogs want/have, user 2026-10-21): many want it and no more have it than want it = put it first.
    // A hot item goes one tier up (bronze -> silver -> gold), and is at least bronze even when it is cheap today.
    public const int HotWant = 10;
    public static bool Hot(int? want, int? have) => want is { } w && w >= HotWant && w >= (have ?? 0);
    public static string Up(string tier) => tier == PlatinTier ? BronzeTier : tier == BronzeTier ? SilverTier : GoldTier;
    public static string DemandText(int? want, int? have) => $"🔥 {want} samlere ønsker den på Discogs, {have ?? 0} har den";

    public static readonly GoldCategory[] Categories =
    [
        // Ekstra before & Co. - the first category whose words fit is the one (2026-10-31: 14 in stock).
        new(Kinds.AndersAnd, "Anders And Ekstra", "anders and ekstra", ["anders", "and", "ekstra"], false),
        new(Kinds.AndersAnd, "Anders And & Co.", "anders and & co", ["anders", "and"], false),
        new(Kinds.Jumbobog, "Jumbobøger", "jumbobog", ["jumbobog"], true),
        new(Kinds.Tegneserie, "Tintin", "tintin", ["tintin"], false),
        new(Kinds.Tegneserie, "Asterix", "asterix", ["asterix"], false),
        new(Kinds.Tegneserie, "Lucky Luke", "lucky luke", ["lucky", "luke"], false),
        new(Kinds.Tegneserie, "Fantomet", "fantomet", ["fantomet"], false),
        new(Kinds.Tegneserie, "Superserien", "superserien", ["superserien"], false),
        new(Kinds.Tegneserie, "Storm P.", "storm p", ["storm"], false),
        new(Kinds.Tegneserie, "Gyldenspjæt", "gyldenspjæt", ["gyldenspjæt"], false),
        // The series in stock 2026-10-31 (user: "expand gold list and silver and bronze?").
        // Blade, filed with the superhero blade (Serieblade) since 2026-11-02 - Kinds.SeriesKind.
        new(Kinds.Superhelte, "Jonah Hex", "jonah hex", ["jonah", "hex"], false),
        new(Kinds.Superhelte, "Basserne", "basserne", ["basserne"], false),
        new(Kinds.Superhelte, "Kong Kylie", "kong kylie", ["kylie"], false),
        new(Kinds.Superhelte, "Skipper Skræk", "skipper skræk", ["skipper", "skræk"], false),
        new(Kinds.Tegneserie, "Rasmus Klump", "rasmus klump", ["rasmus", "klump"], false),
        new(Kinds.Tegneserie, "Prins Valiant", "prins valiant", ["valiant"], false),
        // Superhelte - numbered issues, like the blade.
        new(Kinds.Superhelte, "X-Men", "x-men", ["men"], true),
        new(Kinds.Superhelte, "Spider-Man", "spider-man", ["spider"], true),
        new(Kinds.Superhelte, "Batman", "batman", ["batman"], true),
        new(Kinds.Superhelte, "Superman", "superman", ["superman"], true),
        new(Kinds.Superhelte, "Fantastic Four", "fantastic four", ["fantastic"], true),
        new(Kinds.Superhelte, "Edderkoppen", "edderkoppen", ["edderkoppen"], true),
        new(Kinds.Superhelte, "Legionnaires", "legionnaires", ["legionnaires"], true),
        // One title each.
        new(Kinds.Bog, "Bøger – 1. udgave", "1. udgave", ["udgave"], false, ByTitle: true),
        new(Kinds.Bog, "Bøger – signeret", "signeret bog", ["signeret"], false, ByTitle: true),
        new(Kinds.Vinyl, "Vinyl", "vinyl lp", [], false, ByTitle: true),
        new(Kinds.Cd, "CD", "cd album", [], false, ByTitle: true),
        new(Kinds.Kassette, "Kassettebånd", "kassettebånd", [], false, ByTitle: true),
        new(Kinds.Vhs, "VHS", "vhs film", [], false, ByTitle: true),
        new(Kinds.Dvd, "DVD", "dvd film", [], false, ByTitle: true),
        new(Kinds.BluRay, "Blu-ray", "blu-ray", [], false, ByTitle: true),
        new(Kinds.Magic, "Magic-kort", "magic the gathering", [], false, ByTitle: true),
    ];

    /// <summary>The product types that have a gold list, in the order of the Guld page.</summary>
    public static string[] Types => ProductTypes.All.Where(t => Categories.Any(c => c.Type == t)).ToArray();

    // Words that make a listing many things, not one issue.
    private static readonly string[] Lots = ["samling", "samlinger", "komplet", "komplette", "stk", "pakke", "kasse", "lot", "bundle",
        "blandet", "blandede", "bind", "dele", "diverse", "flere", "mange", "partier", "parti", "samlemapper", "samlemappe", "årgange",
        // The 2026-10-13 list still had "1961, 48 numre", "155 blade", "52 hæfter i alt", "3 dtk." and bound years at the top.
        "numre", "blade", "hæfter", "dtk", "indbundet", "indbundne"];

    // Not one thing at all (2026-11-15 list): furniture, machines, services and "N LP'er / N dvd" heaps.
    private static readonly string[] NotAThing = ["stol", "lænestol", "sofa", "bord", "skab", "reol", "møbel", "møbler", "fodskammel",
        "maskine", "udlejningsmaskine", "vurdering", "vurderes", "køber", "købes", "opkøb", "pladesamling", "filmsamling", "bogsamling",
        "samlet", "salg", "dødsbo",
        // still on the cleaned list: "Commander decks", a Corgi Batmobile toy, a Samsung 3D home cinema
        "decks", "toys", "corgi", "dinky", "hjemmebiograf", "surround", "afspiller", "blu-ray-afspiller"];
    [GeneratedRegex(@"\b\d{2,}\s*(?:stk\.?\s*)?(?:lp|lp'er|lp’er|plader|cd|cd'er|dvd|dvd'er|vhs|film|bøger|blade|kort|tegneserier)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HeapRx();
    public static bool Junk(string name) => HeapRx().IsMatch(name) || ListingParse.Words(name).Any(w => NotAThing.Contains(w));

    // A reprint is not the issue it copies: "Genoptryk af nr. 1 marts 1949" sold as gold for nr. 1 1949 (2026-10-13).
    private static readonly string[] Reprints = ["genoptryk", "genoptrykt", "nyoptryk", "faksimile", "reprint"];

    // Not a blad, album or book: the first gold list (2026-10-12) had an Omega "TinTin" watch, a 50 euro Asterix coin,
    // posters, Storm P porcelain figures and framed notice boards at the top.
    private static readonly string[] NotPaper = ["ur", "armbåndsur", "omega", "rolex", "mønt", "mønter", "euro", "proof", "plakat", "plakater",
        "poster", "figur", "figurer", "porcelæn", "porcelænsfigur", "statue", "kunsttryk", "litografi", "tryk", "serigrafi", "ramme",
        "indrammet", "opslagstavle", "lampe", "krus", "kop", "tallerken", "platte", "skilt", "emaljeskilt", "frimærke", "frimærker",
        "legetøj", "bamse", "puslespil", "spil", "tshirt", "t-shirt", "trøje", "kasket", "dvd", "vhs", "film", "lp", "vinyl", "cd",
        "bing", "grøndahl", "royal", "copenhagen", "maleri", "tegning", "original-tegning", "akvarel", "nøglering", "pin", "badge"];

    // The same for the other product types: the machine, not the record or the film; single cards, not sealed boxes.
    private static readonly Dictionary<string, string[]> NotThis = new()
    {
        [ProductTypes.Musik] = ["pladespiller", "forstærker", "højttaler", "højttalere", "receiver", "radio", "båndoptager", "walkman",
            "grammofon", "nål", "pickup", "plakat", "plakater", "poster", "tshirt", "t-shirt", "ramme", "indrammet", "dvd", "vhs", "bog"],
        [ProductTypes.Film] = ["afspiller", "player", "videomaskine", "maskine", "fjernbetjening", "plakat", "plakater", "poster", "figur",
            "figurer", "kamera", "fjernsyn", "bog", "vinyl"],
        [ProductTypes.Magic] = ["booster", "display", "sleeves", "playmat", "binder", "æske", "deck", "bundle", "starter"],
        [ProductTypes.Boeger] = ["dvd", "vhs", "vinyl", "plakat", "poster", "figur", "maleri", "tegning", "litografi", "kunsttryk"],
    };

    private static string[] NotFor(GoldCategory c) => NotThis.GetValueOrDefault(c.Type) ?? NotPaper;

    /// <summary>The dearest single issues (or titles) among the listings, grouped by issue (or title), top 50 per tier.</summary>
    public static List<GoldEntry> Pick(GoldCategory c, IEnumerable<Offer> offers, string source, DateTime now)
    {
        var single = new List<(string Number, int? Year, string Title, Offer Offer)>();
        var not = NotFor(c);
        foreach (var o in offers)
        {
            if (o.Price is not { } kr || kr <= 0 || ListingParse.Placeholder(kr)) continue;
            var words = ListingParse.Words(o.Name);
            if (!c.MustHave.All(m => words.Any(w => w.StartsWith(m)))) continue;
            if (Junk(o.Name) || words.Any(w => Lots.Contains(w) || not.Contains(w) || Reprints.Contains(w))
                || RangeRx().IsMatch(o.Name) || DecadeRx().IsMatch(o.Name)) continue;
            if (c.ByTitle)
            {
                // One title: the listing's own words are what an item is matched against.
                if (Item.TitleKey(o.Name).Length < 4) continue;
                single.Add(("", null, Item.TitleKey(o.Name), o));
                continue;
            }
            if (c.Kind == Kinds.AndersAnd && words.Contains("bog")) continue;   // "Anders And bog – En daglig dosis" is a book, not the blad
            var number = NumberRx().Match(o.Name) is { Success: true } n ? n.Groups[1].Value.TrimStart('0') : "";
            if (number == "" && words.Contains("årgang")) continue;   // "årgang 1986" with no number is the whole year
            int? year = YearRx().Matches(o.Name).Select(m => int.Parse(m.Value)).Distinct().ToList() is { Count: 1 } ys ? ys[0] : null;
            if (number == "" && (c.NeedsNumber || year is null)) continue;   // one issue must be named
            single.Add((number, year, "", o));
        }
        return single.GroupBy(x => (x.Number, x.Year, x.Title))
            .Select(g =>
            {
                var prices = g.Select(x => (int)x.Offer.Price!.Value).OrderBy(p => p).ToList();
                var top = g.MaxBy(x => x.Offer.Price)!.Offer;
                return new GoldEntry
                {
                    Category = c.Name, Kind = c.Kind, Number = g.Key.Number, Year = g.Key.Year, Name = top.Name,
                    Kr = prices[prices.Count / 2], Listings = prices.Count, Source = source, Url = top.Url, SeenAt = now,
                };
            })
            .Where(e => e.Kr >= BronzeFrom)
            .GroupBy(e => TierOf(e.Kr)).SelectMany(t => t.OrderByDescending(e => e.Kr).Take(PerTier))
            .OrderByDescending(e => e.Kr).ToList();
    }

    /// <summary>The one-line answer to "is this worth looking into?" (user 2026-10-12: "when I scan or look at one
    /// product i need to see if it is interesting to make further investigation or not"). Its own valued price first
    /// (when the hunter has one), then the exact issue on the list, then "the series has valuable issues - check".
    /// Null = ordinary, nothing to dig into.</summary>
    public static string? Interesting(IReadOnlyList<GoldEntry> list, string kind, string title, string series, string number, int? year, decimal? ownPrice = null,
        int? want = null, int? have = null, string own = "")
    {
        // A gold entry for a SPECIAL version (trykvariant, uden dato, signeret ...) only counts for a thing marked so (user 2026-11-24:
        // Anders And 17/1973 was gold from a "Trykvariant" listing - ours has the date).
        list = list.Where(e => !FixedPrice.SpecialVersion(e.Name, own == "" ? title : own)).ToList();
        var hot = Hot(want, have);
        if (ownPrice is { } p && p >= PlatinFrom)
            return hot ? $"{BadgeOf(Up(TierOf((int)p)))} – vurderet til ca. {p:0} kr · {DemandText(want, have)}" : $"{BadgeOf(TierOf((int)p))} – vurderet til ca. {p:0} kr";
        if (hot) return $"{BadgeOf(BronzeTier)} – {DemandText(want, have)}" + (ownPrice is { } low ? $" (vurderet til ca. {low:0} kr)" : "");
        if (Match(list, kind, title, series, number, year) is { } e) return $"{e.Badge} – {e.Category} {e.Issue} sælges for ca. {e.Kr} kr";
        var words = ListingParse.Words($"{title} {series}");
        // "Måske" is for a numbered series with valuable issues; a single title is either on the list or not.
        var cat = Categories.FirstOrDefault(c => !c.ByTitle && c.Kind == kind && c.MustHave.All(m => words.Any(w => w.StartsWith(m))));
        if (cat is null) return null;
        if (year is not null && list.Where(e => e.Category == cat.Name && e.Number == "" && e.Year == year).MaxBy(e => e.Kr) is { } sameYear)
            return $"🔎 MÅSKE – tjek nærmere: et {cat.Name} fra {year} sælges for ca. {sameYear.Kr} kr. Se om det er dette nummer.";
        // Only the valuable issues it could still be: a number or year we know and that differs rules an entry out
        // (user 2026-10-31 "I want to fix all Måske" - nr. 5 from 1980 is not nr. 17 from 1973).
        var num = number.Trim().TrimStart('0');
        var valuable = list.Where(e => e.Category == cat.Name && e.Kr >= SilverFrom
            && (e.Number == "" || num == "" || e.Number == num) && (e.Year is null || year is null || e.Year == year)).ToList();
        if (valuable.Count == 0) return null;
        var years = valuable.Where(e => e.Year is not null).Select(e => e.Year!.Value).OrderBy(y => y).ToList();
        var span = years.Count == 0 ? "" : years[0] == years[^1] ? $" fra {years[0]}" : $" fra {years[0]}-{years[^1]}";
        return $"🔎 MÅSKE – tjek nærmere: {cat.Name} har {valuable.Count} numre{span} til 200 kr eller mere. Se om det er et af dem på Guld-listen.";
    }

    /// <summary>The mark as bidders on Live Auktion see it (2026-10-12: "put interesting and bronze, silver, gold on
    /// liveauctions"): the badge and what it goes for elsewhere - no internal words like "Guld-listen".</summary>
    public static string? ForAuction(IReadOnlyList<GoldEntry> list, string kind, string title, string series, string number, int? year, decimal? ownPrice = null,
        int? want = null, int? have = null, string own = "")
    {
        list = list.Where(e => !FixedPrice.SpecialVersion(e.Name, own == "" ? title : own)).ToList();
        var hot = Hot(want, have);
        if (ownPrice is { } p && p >= PlatinFrom)
            return $"{BadgeOf(hot ? Up(TierOf((int)p)) : TierOf((int)p))} – sælges for ca. {p:0} kr andre steder" + (hot ? " · eftertragtet af samlere" : "");
        if (hot) return $"{BadgeOf(BronzeTier)} – eftertragtet af samlere";
        if (Match(list, kind, title, series, number, year) is { } e) return $"{e.Badge} – sælges for ca. {e.Kr} kr andre steder";
        return Interesting(list, kind, title, series, number, year) is { } note && note.StartsWith("🔎")
            ? "🔎 MÅSKE – fra en serie med eftertragtede samlernumre" : null;
    }

    /// <summary>Order for "go through all interesting in one go": gold, silver, bronze, then "tjek nærmere".</summary>
    public static int Rank(string note) => note.StartsWith("💠") ? 0 : note.StartsWith("🏆") ? 1 : note.StartsWith("🥈") ? 2 : note.StartsWith("🥉") ? 3 : note.StartsWith("💎") ? 4 : 5;
    /// <summary>The highest Rank a mark buyers see can have (Måske is ours).</summary>
    public const int LastShownRank = 4;
    /// <summary>Lager's "interessante" list goes only this far (user 2026-11-30, "INTERESSANTE PÅ LAGER IS WRONG" -> "Only 100 kr+ and
    /// Guld-list"): Super diamant, Guld, Sølv, Bronze - no Platin (50-99 kr) and no Discogs demand on its own.</summary>
    public const int InterestingUpTo = 3;
    /// <summary>The kinds of "interesting", in order, for buttons: Guld, Sølv, Bronze, Platin, Måske (user 2026-10-12, Platin 2026-11-02).</summary>
    public static readonly string[] InterestingKinds = ["💠 Super diamant", "🏆 Guld", "🥈 Sølv", "🥉 Bronze", "💎 Platin", "🔎 Måske"];

    /// <summary>Is this thing on the gold list? Same kind, the category's words in its title or series, and the same
    /// issue: number when the entry has one, year when the entry has one.</summary>
    public static GoldEntry? Match(IReadOnlyList<GoldEntry> list, string kind, string title, string series, string number, int? year, string own = "")
    {
        // A reprint is never the valuable original (user 2026-11-30: "SÆRUDGAVE IS IN THE TOP LEFT CORNER. IT WILL NEVER BE THERE IF
        // SPECIAL" - an "Anders And nr. 1 1949" was a Særudgave with stories from nr. 1, priced 25000 kr from the original).
        if (IsReprint($"{title} {own}")) return null;
        list = list.Where(e => !FixedPrice.SpecialVersion(e.Name, own == "" ? title : own)).ToList();
        var words = ListingParse.Words($"{title} {series}");
        var num = number.Trim().TrimStart('0');
        return list.Where(e => e.Kind == kind && Categories.FirstOrDefault(c => c.Name == e.Category) is { } c
                && (c.ByTitle
                    ? TitleIn(e.Name, title)
                    : c.MustHave.All(m => words.Any(w => w.StartsWith(m)))
                      && (e.Number == "" || e.Number == num)
                      && (e.Year is null || e.Year == year)
                      && (e.Number != "" || e.Year is not null)
                      // A weekly blad has 52 issues a year: a listing with only the year is not this issue (2026-10-12).
                      && (e.Number != "" || kind != Kinds.AndersAnd)
                      // ... and a number without a year is not either: the numbers start over every year (2026-11-02, one
                      // "Anders And & Co nr. 51" listing made seven julenumre 1968-2010 bronze).
                      && (e.Year is not null || kind != Kinds.AndersAnd)))
            .MaxBy(e => e.Kr);
    }

    /// <summary>Særudgave, genoptryk, faksimile, "udvalgte historier fra" - the thing is a later reprint, not the original issue.</summary>
    public static bool IsReprint(string text)
    {
        var t = (text ?? "").ToLowerInvariant();
        return ReprintWords.Any(t.Contains);
    }
    private static readonly string[] ReprintWords = ["særudgave", "genoptryk", "faksimile", "facsimile", "reprint", "udvalgte historier fra", "jubilæumsudgave"];

    // Every word of the item's title is in the listing's title. One short word ("Mort", "Heat") is too little to be sure.
    private static bool TitleIn(string listing, string title)
    {
        var want = ListingParse.Words(title);
        // Words that say nothing about WHICH record or film it is (2026-11-30: Kasper Winding "The Collection" and John Denver "The
        // Complete Collection" were Guld from a Pink Floyd "Complete Studio Recordings Collection" box at 1793 kr) - they must
        // match, but they are not enough on their own.
        var telling = want.Where(w => !GeneralWords.Contains(w)).ToList();
        if (telling.Count == 0 || (telling.Count == 1 && telling[0].Length < 6)) return false;
        var have = ListingParse.Words(listing).ToHashSet();
        return want.All(have.Contains);
    }

    private static readonly HashSet<string> GeneralWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "of", "and", "og", "de", "det", "den", "collection", "complete", "collected", "greatest", "hits", "best",
        "very", "essential", "ultimate", "definitive", "anthology", "edition", "limited", "deluxe", "box", "set", "boks", "vol",
        "volume", "the", "music", "songs", "album", "albums", "studio", "recordings", "live", "gold", "platinum", "classics",
        "season", "series", "sæson", "serie", "hele", "første", "anden", "tredje", "movie", "movies", "film", "samling", "bedste",
    };

    [GeneratedRegex(@"(?:\bnr\.?|\bno\.?|#)\s*(\d{1,4})\b", RegexOptions.IgnoreCase)]
    private static partial Regex NumberRx();
    [GeneratedRegex(@"\b(19[3-9]\d|20[0-2]\d)\b")]
    private static partial Regex YearRx();
    [GeneratedRegex(@"\b\d{1,4}\s*-\s*\d{1,4}\b")]
    private static partial Regex RangeRx();
    // "1960'erne", "1980’erne", "1950’ rene": a decade is many issues.
    [GeneratedRegex(@"\b(?:19|20)\d0\s*['’´]?\s*(?:erne|rne|rene)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DecadeRx();
}
