namespace ITMartinLager.Domain;

// Kinds, Conditions, EditionHints, BoxCodes, Barcodes and Found are the shared words in ITMartinVarer.Contracts.

// Has the price hunter valued it? (user 2026-10-12: "it should be the type of product and a IsValued flag ... and the
// valued price on the sites" - instead of choosing a box). Worked out from the item, never stored.
public static class Valuations
{
    // InDeal: sold in a deal (Shop.DealFor) - the deal IS its price (user 2026-10-31: "there should not be any Ingen pris fundet?").
    public const string Valued = "Vurderet", InDeal = "I tilbud", Waiting = "Venter på pris", NoPrice = "Ingen pris fundet";
    /// <summary>Found 50 kr or more and no own price yet (ShopDeals.AssessFromKr, 2026-11-03): a person sets the price.</summary>
    public const string Assess = "Skal vurderes";
    public static readonly string[] All = [Assess, Valued, InDeal, Waiting, NoPrice];
}

public static class Statuses
{
    public const string Lager = "På lager", TilSalg = "Til salg", PaaAuktion = "På auktion", Solgt = "Solgt",
        // Fund (2026-11-03): seen for sale somewhere else, not ours yet - "Tog den" makes it På lager, Færdig makes the rest
        // Ikke købt (kept, so the next visit shows what was there and what it was worth). Neither is ever for sale.
        Fund = "Fund", IkkeKoebt = "Ikke købt";
    public static readonly string[] All = [Lager, TilSalg, PaaAuktion, Solgt, Fund, IkkeKoebt];

    /// <summary>Ours: everything but Fund and Ikke købt.</summary>
    public static bool Ours(string status) => status is not (Fund or IkkeKoebt);
}

// Which items a list looks at (user 2026-11-03: "I could not search for only the new products... i also had to see the
// existing ones"): all, the ones registered since a moment (today, the last 7 days), and/or one box.
// Also one main category and/or one language (2026-11-03: "split up in the main categories").
public sealed record ItemScope(DateTime? SinceUtc = null, int? BoxId = null, string? Category = null, string? Language = null)
{
    public static readonly ItemScope All = new();
    public bool IsAll => SinceUtc is null && BoxId is null && Category is null && Language is null;
    public bool Holds(Item i) => (SinceUtc is null || i.CreatedAt >= SinceUtc) && (BoxId is null || i.BoxId == BoxId)
        && (Category is null || i.Category == Category) && (Language is null || i.Language == Language);

    private static readonly TimeZoneInfo Dk = Find("Europe/Copenhagen");
    private static TimeZoneInfo Find(string id) { try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { return TimeZoneInfo.Utc; } }

    /// <summary>Midnight in Denmark, n days back (0 = today), as UTC - CreatedAt is stored in UTC.</summary>
    public static DateTime DanishMidnightUtc(DateTime nowUtc, int daysBack = 0)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Dk).Date.AddDays(-daysBack);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Dk);
    }
}

// A box, shelf or crate with a printed QR label - the only "where is it" the register needs.
/// <summary>The stock is scanned in rounds (user 2026-11-03: "i will go with iterations... i have like +150000 products... My first
/// iteration was the loppemarked... second iteration will be 5000 more", "all products right now should be Iteration 1 -> stored in
/// Malenes basement", "When I begin scanning again the goal is 5000 products"). Goal = how many things the round aims for.</summary>
public sealed record Iteration(int Number, string Name, string Place, int? Goal);

public static class Iterations
{
    public static readonly Iteration[] All =
    [
        new(1, "Iteration 1 – loppemarkedet", "Malenes kælder", null),
        new(2, "Iteration 2", "", 5000),
    ];

    /// <summary>The round new boxes belong to.</summary>
    public static Iteration Current => All[^1];

    public static Iteration? Of(int number) => All.FirstOrDefault(i => i.Number == number);
}

public sealed class Box
{
    public int Id { get; set; }
    public string Code { get; set; } = "";       // K0001 - on the label
    public string Place { get; set; } = "";      // "Garagen, reol 3"
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    /// <summary>A Fund session's box (Vareinfo, 2026-11-03): its things are not ours yet.</summary>
    /// <summary>The Vareinfo button the photos were taken under ("Blade og album", "Blandet") - the reader is told what the
    /// pile mostly is (2026-11-10). "" = an old or hand-made box.</summary>
    public string Kind { get; set; } = "";
    public bool Fund { get; set; }
    /// <summary>Whose things are in the box when they are not ours (Vareinfo session "Marianne – 27. november", 2026-11-27): every
    /// thing read into it gets the name as Item.Seller - the small mark. "" = ITMartin's own.</summary>
    public string Seller { get; set; } = "";
    /// <summary>Which round of scanning the box belongs to (Iterations; 0 = before 2026-11-03, set to 1 then).</summary>
    public int Iteration { get; set; }

    public int Number => BoxCodes.Number(Code);

    /// <summary>What a person calls the box: the session name written on it ("Blade og album – 10. november", user 2026-11-10:
    /// "boxes are not relevant only days/sessions - i write on the box: sessionname"), else its code.</summary>
    public string Label => Note.Trim() != "" ? Note.Trim() : Code;

    /// <summary>A test box (user 2026-10-24: "when I call it something like Test ... the products are only for show"):
    /// its placering starts with "Test". Its things can be shown in the shop but are never sold.</summary>
    public bool IsTest => IsTestName(Place) || BoxCodes.IsTest(Code);
    public static bool IsTestName(string place) => place.TrimStart().StartsWith("test", StringComparison.OrdinalIgnoreCase);

    public static string CodeFor(int n) => BoxCodes.For(n);

    // The next code after the last one: K0001, K0002 ...
    public static string NextCode(string? last) => BoxCodes.Next(last);
}

public sealed class Item
{
    public int Id { get; set; }
    public string Kind { get; set; } = Kinds.Andet;
    public string Title { get; set; } = "";
    public string Series { get; set; } = "";     // "Anders And & Co.", "Fantomet", "PlayStation 2"
    public string Number { get; set; } = "";     // issue / volume / card number, as printed
    public int? Year { get; set; }
    public string Platform { get; set; } = "";   // console games
    public string Artist { get; set; } = "";     // CDs (and author for books)
    public string Condition { get; set; } = "God";
    public string Usage { get; set; } = Usages.Used;   // Brugt / Ny (Usages) - new = never sold before, priced against new prices
    // The main category (ProductTypes.For: kind + series + year) and the language (Languages) - kept on the row so lists can
    // filter on them (user 2026-11-03: "split up in the main categories", "all cats should have an English"). Set by Touch.
    public string Category { get; set; } = ProductTypes.Andet;
    public string Language { get; set; } = "";
    /// <summary>The genre (Genres, user 2026-11-07: "danktop, indie, pop") - set once from a free source by the genre job;
    /// GenreAt = when it was looked up (null = not yet), so nothing is asked twice.</summary>
    public string Genre { get; set; } = "";
    /// <summary>A finer genre for books (2026-11-21, user "Or sub genres as well"): "Spionthriller", "Nordisk krimi" ... or "".</summary>
    public string SubGenre { get; set; } = "";
    /// <summary>The maker who owns it and gets the money when it sells ("" = ITMartin's own). 2026-11-10 Strikkeshoppen: her things, sold by Martin for a share.</summary>
    public string Seller { get; set; } = "";
    /// <summary>More photos of the same thing after the main one (ItemPhoto): photos/items/&lt;id&gt;-2.jpg, -3 ... (user 2026-11-10:
    /// "make it possible to add more than one picture"). At most Item.MaxMorePhotos.</summary>
    public int MorePhotos { get; set; }
    public const int MaxMorePhotos = 7;
    public DateTime? GenreAt { get; set; }
    /// <summary>When Vurdering's AI looked at this Ting/Strik thing for a description (ThingText) - null = not yet.</summary>
    public DateTime? DescribedAt { get; set; }
    // Discogs collectors (2026-10-21): how many want this release and how many have it - demand, not price.
    public int? Want { get; set; }
    public int? Have { get; set; }
    public int Quantity { get; set; } = 1;
    public int? BoxId { get; set; }
    public Box? Box { get; set; }
    public int? PhotoId { get; set; }
    public decimal? Price { get; set; }          // kr, set by a person
    public decimal? PriceHint { get; set; }      // kr, the suggested SHOP price: 25 % under the other sites below 100 kr, else 10 % (Pricing.ShopPrice)
    public int? StickerKr { get; set; }          // kr written on the thing itself (a price sticker) - read with the photo, 2026-11-15
    public string Deal { get; set; } = "";       // ShopDeal.Name it is sold in (Shop.DealFor, kept fresh by the price hunter job)
    // "Sjælden – vurderes manuelt" (user 2026-11-16: "i want all interesting to be manually step", "make comments on them and
    // maybe add to auction"): a person marked it rare - never in a deal (not the 3 kr bin), never an automatic price, waits in
    // Vurdering's "Skal vurderes" until a person sets the price, sends it to auction, or says "Ikke sjælden". Comment = Note.
    public bool Rare { get; set; }
    // A bad photo is not shown on bogshoppen.dk (user 2026-11-16: "I want a way to not show the bad pictures") - the thing is
    // still for sale, "billede kommer" until a new photo is taken. Kept in Lager, so it can be shown again.
    public bool PhotoHidden { get; set; }
    // Where on the pile photo the reader saw it, "left;top;right;bottom" as fractions (user 2026-11-16: "how can i see which one
    // it is" -> "yes build it") - so Ret udsnittet can frame it. Kept from the reading at no extra cost; "" for older things.
    public string PileArea { get; set; } = "";
    // Our suggested price when it sold (2026-11-16 price analysis, "learn from own sales"): what really sells vs what we said.
    public int? HintAtSale { get; set; }

    // The own photo's size (2026-11-16, user: "all the bad pictures I can not have in the shop"): measured from the file by
    // PhotoCheckJob (no AI), again whenever the thing changed after the last measure (a new cut-out, a mark painted over).
    public int? PhotoW { get; set; }
    public int? PhotoH { get; set; }
    public DateTime? PhotoMeasuredAt { get; set; }

    /// <summary>Why the shop shows no photo, or "" when it is fine: hidden by a person, only the whole pile photo, a thin strip
    /// (more than ShopPhotos.MaxRatio), or too small. Not measured yet = fine (the job measures new ones within minutes).</summary>
    public string ShopPhotoProblem =>
        PhotoHidden ? "skjult"
        : ItemPhoto == "" ? (PhotoId is not null ? "hele bunken" : "intet billede")
        : PhotoW is not { } w || PhotoH is not { } h ? ""
        : Math.Min(w, h) < ShopPhotos.MinSide ? "for lille"
        : (double)Math.Max(w, h) / Math.Max(1, Math.Min(w, h)) > ShopPhotos.MaxRatio ? "smal stribe"
        : "";

    public PhotoArea? PileBox => PileArea.Split(';') is { Length: 4 } p
        && p.All(x => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))
        ? PhotoArea.From(p.Select(x => double.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToList(), 0.005) : null;

    public static string AreaText(PhotoArea? a) => a is null ? ""
        : string.Join(';', new[] { a.Left, a.Top, a.Right, a.Bottom }.Select(v => Math.Round(v, 4).ToString(System.Globalization.CultureInfo.InvariantCulture)));
    public decimal? SimilarHint { get; set; }    // kr, the middle price of "magen til" when nothing exact is for sale - a pointer, not a price
    public string MagicRef { get; set; } = "";
    public string Barcode { get; set; } = "";    // EAN/ISBN when scanned   // card id in the MTG Scanner, so a new fetch updates instead of duplicating
    public string Status { get; set; } = Statuses.Lager;
    public string Note { get; set; } = "";
    // What makes it interesting - the shop's focus (user 2026-10-05: "it is the interest we focus on"), shown even
    // when the item is cheap: who drew it, which story is in it, what was special that year. AI draft, edited by hand.
    public string Interest { get; set; } = "";
    public double Confidence { get; set; } = 1;
    public string ItemPhoto { get; set; } = "";  // own photo of just this item (for auctions/shop), relative to the data dir

    // Sales. AuctionItemId = the item's id in Live Auktion while it is up for auction; the result is copied here,
    // because Live Auktion deletes an auction 7 days after it was created.
    public string AuctionItemId { get; set; } = "";
    public string AuctionCode { get; set; } = "";
    public decimal? SoldPrice { get; set; }
    public string SoldTo { get; set; } = "";
    public DateTime? SoldAt { get; set; }  // how sure the AI was; < 0.6 = check it
    public string Search { get; set; } = "";     // lower-case title + series + number + year, for LIKE search
    public DateTime? PricesAt { get; set; }      // when the price hunter last searched every source for it
    // Kolofon (2026-10-11, user: "to save in db and get price just cover. A job can run through kolofon if needed"):
    // a photo of the title page's back, only for books whose prices say the edition matters; KolofonReader reads it.
    public string KolofonPhoto { get; set; } = "";   // relative to the data dir
    public DateTime? KolofonAt { get; set; }         // when the AI read it - null = waiting
    public string Edition { get; set; } = "";        // "1. udgave, 1. oplag"
    public string Publisher { get; set; } = "";
    public string EditionHint { get; set; } = "";    // EditionHints - from the cover
    // "Vis på forsiden" (user 2026-10-15: "the app that handles the products need to put products onto Homepage" - not a
    // webshop feel, interest oriented): chosen by a person, shown on bogshoppen.dk and itmartin.dk as "Fundet i kasserne".
    public DateTime? FeaturedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // "Anders And & Co. · nr. 12 · 1968" - how an item is named everywhere (lists, auctions, labels).
    public string Line() => string.Join(" · ", new[]
    {
        Artist, Title,
        Series != "" && !Title.Contains(Series, StringComparison.OrdinalIgnoreCase) ? Series : "",
        Number != "" ? "nr. " + Number : "", Year?.ToString() ?? "", Platform,
    }.Where(s => !string.IsNullOrWhiteSpace(s)));

    // The item photo's name in a download (user 2026-10-19): id first (unique, sorts), then what it is. Only characters
    // Windows, Mac and phones all accept; the server is Linux, so Path.GetInvalidFileNameChars is not enough.
    public string PhotoFileName()
    {
        var text = new string(Line().Select(c => char.IsControl(c) || "\\/:*?\"<>|·".Contains(c) ? ' ' : c).ToArray());
        text = string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
        if (text.Length > 80) text = text[..80].TrimEnd(' ', '.');
        return text == "" ? $"{Id}.jpg" : $"{Id} {text}.jpg";
    }

    public string Valuation => Rare && Price is not > 0 ? Valuations.Assess : Deal != "" ? Valuations.InDeal : PriceHint is > 0 ? Valuations.Valued : PricesAt is null ? Valuations.Waiting : Valuations.NoPrice;

    // Same thing in the same condition = one row with a higher quantity, so 7 copies of Anders And 12/1968 stay one
    // line however many photos they turned up in. Whether a second photo IS a second copy, the person decides in Vareinfo.
    public bool SameAs(Found f) =>
        Kind == f.Kind && Condition == f.Condition && Usage == Usages.Normalise(f.Usage) && Year == f.Year
        && Eq(Title, f.Title) && Eq(Artist, f.Artist) && Eq(Series, f.Series) && Eq(Number, f.Number) && Eq(Platform, f.Platform);

    // "Is this the thing we already have?" for a photo taken again: only what identifies it - the title (case, spaces and
    // punctuation ignored: "Start-Up: 5-String Banjo" = "Start-Up 5-String Banjo"), and number and year when both have
    // one. Condition, series, author and kind are read a little differently from photo to photo (2026-10-12: the same
    // pile photographed twice matched only 4 of 8 on the strict SameAs).
    // A scanned barcode gives the publisher's full title ("Absolute Beginners Keyboard: The Complete Picture Guide ...")
    // where the photo gave the cover's - so one title starting with the other counts too, and the same barcode always.
    public bool LooksLike(Found f)
    {
        if (Barcode != "" && f.Barcode != "" && Barcode == f.Barcode) return true;
        string a = TitleKey(Title), b = TitleKey(f.Title);
        if (a == "" || b == "") return false;
        // A short title that starts the other one counts too when the author is the same (Rico's test 2026-11-03: "Mit liv" and
        // "Mit liv – Tiderne Skifter" by Jørn Jønke / Jønke became two things).
        var prefix = a.StartsWith(b) || b.StartsWith(a);
        // The series in front of the title, read once into the title and once into the series (user's test 2026-11-10: "Morgenthalers
        // dyrefabler – Anker på fryseren" and "Anker på fryseren" in series "Morgenthalers Dyrefabler" became two things): the
        // series + title is the same, or one title ends with the other (at least 8 letters).
        var withSeries = TitleKey(Series + Title) is var sa && TitleKey(f.Series + f.Title) is var sb && (sa == b || sb == a || sa == sb);
        var suffix = (a.EndsWith(b) || b.EndsWith(a)) && Math.Min(a.Length, b.Length) >= 8;
        // A letter or two read wrong (user's test 2026-11-10: "Sallies historier" / "Sallie historier", "Elasticina" / "Elastiena"):
        // 1 letter from 8 letters, 2 from 14 - never when a digit differs ("Lucky Luke 12" / "Lucky Luke 13" are two things).
        var misread = Digits(a) == Digits(b) && Distance(a, b) <= (Math.Min(a.Length, b.Length) >= 14 ? 2 : Math.Min(a.Length, b.Length) >= 8 ? 1 : 0);
        var titles = a == b || withSeries || suffix || misread || (prefix && Math.Min(a.Length, b.Length) >= 8)
            || (prefix && Math.Min(a.Length, b.Length) >= 4 && SameAuthor(Artist, f.Artist));
        return titles
            && (Number.Trim() == "" || f.Number.Trim() == "" || Eq(Number, f.Number))
            && (Year is null || f.Year is null || Year == f.Year);
    }

    /// <summary>A scan of something we registered from a photo: the item gets the barcode (an ISBN makes the price
    /// hunter search again for exactly that edition). False when it already had one.</summary>
    public bool GiveBarcode(string code)
    {
        if (Barcode != "" || string.IsNullOrWhiteSpace(code)) return false;
        Barcode = code.Trim();
        if (Barcodes.IsIsbn(Barcode)) PricesAt = null;
        Touch();
        return true;
    }

    /// <summary>Another row of what looks like the same thing (other box, other condition) - "Vi har flere".</summary>
    public bool LooksLike(Item o) => o.Id != Id && LooksLike(new Found(o.Kind, o.Title, o.Artist, o.Series, o.Number, o.Year,
        o.Platform, o.Condition, o.Quantity, o.Confidence, "", Barcode: o.Barcode));

    /// <summary>Both name an author and share a word of the name ("Jørn Jønke" / "Jønke").</summary>
    private static bool SameAuthor(string a, string b)
    {
        static HashSet<string> Words(string s) => s.ToLowerInvariant().Split(' ', ',', '&', '.', '-')
            .Select(w => new string(w.Where(char.IsLetter).ToArray())).Where(w => w.Length >= 3).ToHashSet();
        var x = Words(a);
        return x.Count > 0 && Words(b).Overlaps(x);
    }

    private static string Digits(string key) => new(key.Where(char.IsDigit).ToArray());

    /// <summary>Letters to change, add or remove to get from one title key to the other (Levenshtein; the keys are short).</summary>
    private static int Distance(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2) return 3;   // more than LooksLike ever allows
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var cur = new int[b.Length + 1];
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = cur;
        }
        return prev[b.Length];
    }

    public static string TitleKey(string title) => new(title.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static bool Eq(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    public static Item From(Found f, int? boxId, int? photoId)
    {
        var item = new Item
        {
            Kind = f.Kind, Title = f.Title, Artist = f.Artist, Series = f.Series, Number = f.Number, Year = f.Year,
            Platform = f.Platform, Condition = f.Condition, Quantity = f.Quantity, Confidence = f.Confidence,
            Note = f.Note, Interest = f.Interest, Barcode = f.Barcode, PriceHint = f.PriceHint, EditionHint = f.EditionHint, StickerKr = f.StickerKr,
            PileArea = AreaText(f.Area),
            Usage = Usages.Normalise(f.Usage), Publisher = f.Publisher, Language = Languages.Normalise(f.Language),
            BoxId = boxId, PhotoId = photoId,
        };
        // Misspelled title, Fejltryk, Trykvariant, Signeret -> rare, out of the packs, into Vurdering (2026-12-02).
        SpecialEditions.Apply(item, f);
        item.Touch();
        return item;
    }

    /// <summary>One copy is sold: it leaves the stock, and the last one makes the row Solgt (the row keeps saying what
    /// was sold, for whom and for how much). how = "i butikken for 120 kr (ordre 7)".</summary>
    public void SellCopy(int kr, string buyer, DateTime now, string how)
    {
        Quantity = Math.Max(0, Quantity - 1);
        HintAtSale = PriceHint is > 0 ? (int)Math.Round(PriceHint.Value) : HintAtSale;
        if (Quantity == 0)
        {
            Status = Statuses.Solgt;
            SoldPrice = kr;
            SoldTo = buyer;
            SoldAt = now;
            Quantity = 1;
        }
        Note = (Note + $"\nSolgt {now:yyyy-MM-dd} {how}").Trim();
        Touch();
    }

    public void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        Search = string.Join(' ', Title, Artist, Series, Number, Year?.ToString() ?? "", Platform, Kind, Note, Interest, Barcode, Edition, Publisher, EditionHint).ToLowerInvariant();
        if (Films.IsSeason(Kind, Title)) Search += " " + Films.SeasonWord;
        Classify();
    }

    /// <summary>Category from kind, series and year; a missing language is guessed from the title. True when something changed.</summary>
    public bool Classify()
    {
        // A season box gets its series' name (user 2026-11-30: "On series there should be an easy way to get 1,2,3,4,5,6") - then
        // the shop puts all seasons of one series on ONE card with "Læg hele serien i pakken".
        var seasonSeries = Series.Trim() == "" && Films.IsSeason(Kind, Title) ? Films.SeriesOf(Title) : "";
        if (seasonSeries != "") Series = seasonSeries;
        // One template for every season box (user 2026-11-30: "season 24: Use the way that is used for season 1 ... have a template"):
        // "How I Met Your Mother – Sæson 2", number 2 - so the seasons read and sort alike.
        var renamed = false;
        if (Films.SeasonTemplate(Kind, Title, Number, Series) is { } tpl && (tpl.Title != Title || tpl.Number != Number))
        {
            (Title, Number, renamed) = (tpl.Title, tpl.Number, true);
            Search = string.Join(' ', Title, Artist, Series, Number, Year?.ToString() ?? "", Platform, Kind, Note, Interest, Barcode, Edition, Publisher, EditionHint).ToLowerInvariant() + " " + Films.SeasonWord;
        }
        var category = ProductTypes.For(Kind, Series, Year);
        var language = Languages.Normalise(Language) is { Length: > 0 } l ? l : Languages.Guess(Title, Series);
        if (category == Category && language == Language && seasonSeries == "" && !renamed) return false;
        (Category, Language) = (category, language);
        return true;
    }
}

/// <summary>Film on bogshoppen.dk is DVD, Blu-ray and Sæsoner (user 2026-11-02: "film should be DVD, Blueray and Seasons").
/// A season box is a DVD or Blu-ray whose title says so; its search text gets SeasonWord, which the Sæsoner button searches.</summary>
public static partial class Films
{
    public const string SeasonWord = FilmShelves.SeasonWord;

    public static bool IsSeason(string kind, string title) => kind is Kinds.Dvd or Kinds.BluRay && SeasonRx().IsMatch(title);

    /// <summary>"Serie – Sæson N" for a season box whose series and season number can be read; null otherwise (then nothing changes).
    /// Boxes of several seasons ("Seasons 1-3", "The Complete Series") keep their own title.</summary>
    public static (string Title, string Number)? SeasonTemplate(string kind, string title, string number, string series)
    {
        if (!IsSeason(kind, title)) return null;
        var name = series.Trim() != "" ? series.Trim() : SeriesOf(title);
        if (name == "" || SeveralRx().IsMatch(title)) return null;
        var n = SeasonNumber(title) ?? SeasonNumber(number) ?? (int.TryParse(number.Trim(), out var plain) && plain is > 0 and < 40 ? plain : null);
        return n is { } k ? ($"{name} – Sæson {k}", k.ToString()) : null;
    }

    /// <summary>The season number in a text: "Season 2", "Sæson 3", "1. sæson", "Season Seven", "Complete Third Season", "Säsong två".</summary>
    public static int? SeasonNumber(string text)
    {
        var t = (text ?? "").ToLowerInvariant();
        var m = NumberRx().Match(t);
        if (m.Success) foreach (var g in new[] { m.Groups["a"], m.Groups["b"], m.Groups["c"] })
            if (g.Success && Word(g.Value) is { } n) return n;
        return null;
    }

    private static int? Word(string w)
    {
        if (int.TryParse(w, out var d)) return d is > 0 and < 40 ? d : null;
        return w switch
        {
            "one" or "first" or "en" or "et" or "første" or "ett" or "första" => 1,
            "two" or "second" or "to" or "anden" or "andra" or "två" => 2,
            "three" or "third" or "tre" or "tredje" or "tredje" => 3,
            "four" or "fourth" or "fire" or "fjerde" or "fyra" or "fjärde" => 4,
            "five" or "fifth" or "fem" or "femte" => 5,
            "six" or "sixth" or "seks" or "sjette" or "sex" or "sjätte" => 6,
            "seven" or "seventh" or "syv" or "syvende" or "sju" or "sjunde" => 7,
            "eight" or "eighth" or "otte" or "ottende" or "åtta" or "åttonde" => 8,
            "nine" or "ninth" or "ni" or "niende" or "nio" or "nionde" => 9,
            "ten" or "tenth" or "ti" or "tiende" or "tio" or "tionde" => 10,
            _ => null,
        };
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?:season|sæson|säsong|sesong|staffel|series)\s+(?<a>\d+|\p{L}+)|(?<b>\d+)\.?\s*(?:sæson|season|säsong)|complete\s+(?<c>\p{L}+)\s+(?:season|series)|hele\s+(?<c>\p{L}+)\s+sæson")]
    private static partial System.Text.RegularExpressions.Regex NumberRx();
    [System.Text.RegularExpressions.GeneratedRegex(@"seasons?\s*\d+\s*[-–&]\s*\d+|complete\s+series|hele\s+serien|kollektionen|komplet(te)?\s+serie|seasons?\s+\d+\s+(and|og|&)\s+\d+|first\s*&\s*second", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SeveralRx();

    /// <summary>The series a season box belongs to: the title before " – " / " - " ("How I Met Your Mother – Season 2" -> "How I
    /// Met Your Mother", "24 - Season Seven DVD Collection" -> "24"); "" when there is no such dash.</summary>
    public static string SeriesOf(string title)
    {
        var t = (title ?? "").Trim();
        foreach (var dash in new[] { " – ", " - ", " — " })
            if (t.IndexOf(dash, StringComparison.Ordinal) is > 0 and var at) return t[..at].Trim();
        return "";
    }

    /// <summary>The title without "Season 3" / "Kollektionen" words - what a film database knows it by.</summary>
    public static string SeasonWordsOut(string title) => System.Text.RegularExpressions.Regex.Replace(SeasonRx().Replace(title, " "), @"\s+", " ").Trim();

    [System.Text.RegularExpressions.GeneratedRegex(@"\b(seasons?|sæson(er)?|sesong|staffel|säsong|complete\s+\w+\s+series|komplet(te)?\s+serie|kollektionen|hele\s+serien)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex SeasonRx();
}

// One registration photo (kept, so a wrong reading can be checked against the picture).
public sealed class Photo
{
    public int Id { get; set; }
    public string Path { get; set; } = "";       // relative to the data dir
    public int? BoxId { get; set; }
    public int Found { get; set; }
    public DateTime TakenAt { get; set; } = DateTime.UtcNow;
}

// Every book that has been valued on the Bøger page, kept or not (user 2026-10-07: "save all automatically") -
// a searchable record of what was checked and what it was worth, apart from the box register (Items).
public sealed class BookCheck
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int? Year { get; set; }
    public string Condition { get; set; } = "God";
    public string Isbn { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public int? PhotoId { get; set; }
    public string Verdict { get; set; } = "";    // Sælg / Kasse / Genbrug / Tjek selv
    public int? Low { get; set; }                // kr, null = Tjek selv
    public int? High { get; set; }
    public string Demand { get; set; } = "";
    public string SellAt { get; set; } = "";     // DBA / AbeBooks / Bokbörsen / eBay / Bogshoppen
    public string Reason { get; set; } = "";
    public string Dba { get; set; } = "";        // the listing texts as shown, at the time of the check
    public string AbeBooks { get; set; } = "";
    public string AmazonDe { get; set; } = "";   // only on checks before 2026-10-12 (Amazon.de dropped: new prices, no use)
    public string Bokborsen { get; set; } = "";
    public string Nemos { get; set; } = "";
    public string Faraos { get; set; } = "";
    public string Proof { get; set; } = "";      // the listings behind the price: "DBA: name – 45 kr – url", one per line
    public string BoxCode { get; set; } = "";    // set when it was saved into a box
    public string Search { get; set; } = "";
    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;

    public void Touch() => Search = string.Join(' ', Title, Author, Year?.ToString() ?? "", Isbn, Verdict, SellAt).ToLowerInvariant();
}

// What one source said about one item the last time the price hunter asked (2026-10-10, user: "as many places as
// possible"). Ok = false: the site could not be asked (blocked, down) - not the same as "ingen til salg".
public sealed class PriceCheck
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public string Source { get; set; } = "";
    public bool IsNew { get; set; }              // a shop's new price, not a used copy
    public bool Ok { get; set; }
    public int Count { get; set; }               // listings that matched the title
    public int? Low { get; set; }                // kr, the realistic asking prices (over 3x the middle left out)
    public int? Median { get; set; }
    public int? High { get; set; }
    public int? Wild { get; set; }               // highest "urimelig internetpris"
    public bool Ambiguous { get; set; }          // title too broad to know the listings are this book
    public string SearchUrl { get; set; } = "";
    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;
}

// One listing found for an item - the proof: "Fundet på ZVAB til 70 kr (9,37 EUR) · link".
public sealed class PriceFind
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public string Source { get; set; } = "";
    public bool IsNew { get; set; }
    public string Name { get; set; } = "";       // the listing's own title, so a wrong match can be seen
    public int Kr { get; set; }
    public string Original { get; set; } = "";   // "9,37 EUR" when the site is not in kr
    public string Url { get; set; } = "";
    public DateTime FoundAt { get; set; } = DateTime.UtcNow;
    // "Magen til" (user 2026-10-12): not this exact one - the same title in another årgang/issue/edition. Shown as a
    // pointer when nothing exact is for sale, never used as proof for our price.
    public bool Similar { get; set; }
    /// <summary>The listing's own picture, and how alike it looks to our cover, 0-100 (CoverPrints; null = not compared).</summary>
    public string Image { get; set; } = "";
    public int? Look { get; set; }
    /// <summary>Matching points between our front cover and the listing picture (CoverMatch; null = not compared).</summary>
    public int? Cover { get; set; }
}

// AI calls per day - the hard cap on spend lives in the database, so a restart does not reset it.
public sealed class AiDay
{
    public DateOnly Day { get; set; }
    public int Calls { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
}

