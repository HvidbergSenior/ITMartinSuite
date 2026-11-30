namespace ITMartinHjem.Domain;

/// <summary>One line on the front page's price list: what Martin sells, what it costs, and where to go for it.</summary>
/// <param name="Saving">What you save by choosing me (user 2026-11-12: "the savings to use me should be on frontpage") - shown
/// on the tile; the numbers come from the like-for-like comparison on the offer's own page.</param>
public sealed record Offer(string Title, string Text, string Price, string Button, string Href, string Saving = "");

/// <summary>The front page = what I sell + prices (user 2026-11-12: "I need to make my itmartin.dk super simple ...
/// What do I sell -> prices etc"). Prices are the user's own and ALL include moms: remote help = 300 kr per session until satisfied (later 12.11: "price for one session... until done", "i dont like hours"; was 200 kr/hour), photos collected/sorted =
/// 500 kr per cloud in total (one session until done + the sorting, user: "Get it done... And sorted... 500 ialt incl moms"), homepage (2026-11-13): first page free, then 50 % of what you pay today, help 200 kr/time also weekends (before: 10/30/40 kr per WEEK (Selv/Sammen/Fuld hjælp; user later 12.11, was 2/4/5 a day, before that 49/99/149 a month); moving an existing site = 500 kr in total, one session like the photos, user 12.11). Free snebolde = only the live ones that
/// others use (ElPriser, Temperatur, Stem, Snak, Husk).</summary>
/// <summary>A free snebold on the front page (user 2026-11-12: "all snebolde should have prices for paid and description on the
/// differences"): what the free part gives, and - when there is one - the paid part's name and what it adds. Stem has no paid part
/// (user: "It should not be paid") and is off the front page (user 2026-11-12 "remove stem").</summary>
public sealed record Snebold(string Name, string Text, string Href, string Free, string PaidName, string Paid)
{
    public bool HasPaid => PaidName.Length > 0;
}

public static class PriceList
{
    // The buttons open each app's /om (Formål + Sådan bruger du den), not the app itself (user 2026-11-12: "the links go to some
    // of my personal links" - on Martin's own phone the apps open his own Husk list / Snak rooms; a visitor should read first).
    // Temperatur left out of the front page (user 2026-11-12 "Just leave temperatur out here"). One line each = what it does.
    public static readonly IReadOnlyList<Snebold> FreeSnebolde =
    [
        new("ElPriser", "Se, hvornår strømmen er billigst i dag og i morgen.", "https://elpriser.itmartin.dk/om",
            "Prisen nu, de billigste timer og en besked, når strømmen er billig.",
            "MinElpris", "Dine egne apparater: hvad koster det at vaske, lade bilen eller tænde ovnen – og hvornår er det billigst?"),
        new("Snak", "Et privat rum til én sag – uden reklamer.", "https://snak.itmartin.dk/om",
            "Et rum til én sag med beskeder og opgaver. Det smelter, når I er færdige.",
            "Min Snak", "Alle dine rum samlet ét sted, dit eget navn på dem, og de bliver gemt længere. (Kommer snart.)"),
        new("Husk", "Din egen huskeliste – lavet af en med ADHD.", "https://husk.itmartin.dk/om",
            "I dag og i morgen – én ting ad gangen. Tilføj møder og ny post.",
            "Min Husk", "Bolde i luften: alt det, du har i gang, med ét næste skridt – og alle dine aftaler samlet under Alt."),
    ];

    /// <summary>No fixed price on the paid parts yet (user 2026-11-13: "the paid versions cannot have a price yet... It will be
    /// subjective... Who are you? What do you intend to use it for? How many features you want?"). Was 5 kr/uge (12.11).</summary>
    public const string PaidPrice = "prisen aftaler vi sammen";
    public const string PaidPriceWhy = "Prisen aftaler vi sammen – den afhænger af, hvem du er, hvad du vil bruge den til, og hvor mange funktioner du vil have. Intet abonnement.";

    /// <summary>What the three services share - said once above the tiles (2026-11-13).</summary>
    // User 2026-11-20: "remove all about prices also on my homepage" - no kr, no price terms on itmartin.dk until further notice.
    public const string SharedTerms = "Også i weekenden – vi bliver ved, til du er tilfreds.";

    /// <summary>The front of itmartin.dk shows ONLY these three (user 2026-11-30: "on itmartin I need to only show that I sell
    /// elpriser, Cloud and undervisning").</summary>
    public static readonly IReadOnlyList<Offer> Main =
    [
        new("ElPriser – se, hvornår strømmen er billigst",
            "Dagens og morgendagens elpris time for time – og med MinElpris kan du se, hvad det koster at vaske, lade bilen eller tænde ovnen.",
            "", "Se ElPriser", "https://elpriser.itmartin.dk/om"),
        new("Cloud – alle jeres billeder og film samlet ét sted",
            "Facebook, iPhone, Google, gamle harddiske – fra hele familien. Sorteret efter år i ét galleri, uanset hvor mange der er.",
            "", "Sådan gør vi", "/billeder-fra-skyen"),
        new("Undervisning i AI og IT",
            "Jeg underviser hold, foreninger og arbejdspladser – roligt og i jeres tempo. Ingen forkundskaber.",
            "", "Sådan gør vi", "/undervisning"),
    ];

    /// <summary>"Jeg kan også" under the three (user 2026-11-30: "hjemmeside og gamle pcere should be extra like And I can also").</summary>
    public static readonly IReadOnlyList<Offer> Also =
    [
        new("Hjemmesider", "Din egen side – med dine billeder og ord.", "", "", "/din-hjemmeside"),
        new("Nyt liv til gamle pc'er", "Gør den gamle pc hurtig igen.", "", "", "/gamle-pcer"),
        // Back to the shop (2026-11-30: "a connection from bogshoppen to ITMartin and back").
        new("Bogshoppen.dk", "Min egen butik med brugte bøger, film og musik.", "", "", "https://bogshoppen.dk"),
    ];

    public static readonly IReadOnlyList<Offer> Offers =
    [
        new("Hjælp til din pc",
            // Merged texts (user 2026-11-13 "merge the three tjenester ... the text on them"): what all three share - inkl. moms,
            // intet abonnement, også weekenden, fixed price - is ONE line above the tiles (SharedTerms); each tile says only its own.
            "Jeg kigger med på din skærm og hjælper dig, mens du sidder hjemme. Kun på pc.",
            "", "Sådan gør vi", "/hjaelp-over-skaermen", ""),
        new("Alle jeres billeder og film – samlet ét sted",
            "Facebook, iPhone, Google, gamle harddiske – fra hele familien. Sorteret efter år i ét galleri, uanset hvor mange der er.",
            "", "Sådan gør vi", "/billeder-fra-skyen", ""),
        new("Din egen hjemmeside – som du vil have den",
            // User 2026-11-13: first version with one page free, then half of what you pay today; help 200 kr/time also weekends.
            "Jeg laver den sammen med dig – med dine egne billeder og ord. Har du allerede en side, flytter jeg den.",
            "", "Sådan gør vi", "/din-hjemmeside"),
        // User 2026-11-23: "Undervisning should be a sales item as well" - for groups, associations and workplaces, not only LOF.
        new("Undervisning i AI og IT",
            "Jeg underviser hold, foreninger og arbejdspladser – roligt og i jeres tempo. Ingen forkundskaber.",
            "", "Sådan gør vi", "/undervisning"),
        // User 2026-11-23: "my interest in Pc, servers, old machines" -> picked "Nyt liv til gamle pc'er": repair + reuse, not buy new.
        new("Nyt liv til gamle pc'er",
            "Jeg gør din gamle pc, bærbar eller server hurtig og brugbar igen – så du ikke behøver at købe ny.",
            "", "Sådan gør vi", "/gamle-pcer"),
        new("Bøger, tegneserier, film og musik",
            "Brugte ting fra Bogshoppen – med billede.",
            "", "Gå til Bogshoppen", "https://bogshoppen.dk"),
    ];
}
