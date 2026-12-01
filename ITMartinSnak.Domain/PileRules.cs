namespace ITMartinSnak.Domain;

// A Bogshoppen customer's room (2026-12-01, "a vendor at a loppemarked, not a webshop"): the chat plus the pile the customer has
// put aside on bogshoppen.dk. Both see the same pile (Salg holds it) and both may take things out; Martin writes where and when,
// the customer says "Det passer". Every change is a line in the chat, written by "Bogshoppen".
public static class PileRules
{
    /// <summary>CustomerRef of a Bogshoppen customer's room: the prefix + the 8-digit kundenummer.</summary>
    public const string Prefix = "bogshoppen:";

    /// <summary>The name on the chat lines about the pile.</summary>
    public const string Writer = "Bogshoppen";

    /// <summary>What can be done to a pile from the room (Salg decides who may do what).</summary>
    public static readonly IReadOnlySet<string> Acts = new HashSet<string> { "fjern", "annuller", "passer", "sted", "solgt" };

    public static string RefFor(string code) => Prefix + code;

    /// <summary>The kundenummer of a Bogshoppen customer's room, else null.</summary>
    public static string? CustomerOf(Room r) =>
        r.CustomerRef.StartsWith(Prefix, StringComparison.Ordinal) && r.CustomerRef[Prefix.Length..] is { Length: 8 } code && code.All(char.IsDigit)
            ? code : null;

    // Only the customer and Martin (user 2026-12-01: "These customer rooms are only for one customer and me"): the link the customer
    // gets carries a pass and lets that browser in for good; the bare link asks for the customer's 8-digit number first.

    /// <summary>The browser's pass for this room (also the cookie value) - a hash, so the number never sits in the browser.</summary>
    public static string Pass(Room r, string code) => AccessRules.Token(code, $"kunde:{r.Id}:{r.Key}");

    public static string Cookie(Room r) => "snak_k_" + r.Id;

    /// <summary>The room is a customer's, and this browser has not shown the pass or the number yet.</summary>
    public static bool Shut(Room r, string? cookie) => CustomerOf(r) is { } code && cookie != Pass(r, code);

    /// <summary>The typed number or the link's pass opens it.</summary>
    public static bool Opens(Room r, string? typed, string? pass) =>
        CustomerOf(r) is { } code && (pass == Pass(r, code) || new string((typed ?? "").Where(char.IsDigit).ToArray()) == code);

    /// <summary>The customer's name from the room's title ("Bogshoppen · Anna" -> "Anna"), so they never have to type it.</summary>
    public static string NameOf(Room r) => r.Title.StartsWith("Bogshoppen · ", StringComparison.Ordinal) ? r.Title["Bogshoppen · ".Length..] : "Kunde";

    /// <summary>The line when the deal is over: the room melts (scaling - rooms = open deals, not every customer ever).</summary>
    public const string DoneText = "Handlen er afsluttet – tak! Rummet bliver slettet om 14 dage. Lægger du noget nyt til side på bogshoppen.dk, får du et nyt rum.";

    /// <summary>The room's title for a customer ("Bogshoppen · Anna").</summary>
    public static string Title(string? name) => $"Bogshoppen · {(string.IsNullOrWhiteSpace(name) ? "din bunke" : name.Trim())}";
}
