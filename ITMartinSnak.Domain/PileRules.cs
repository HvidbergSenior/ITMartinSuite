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

    /// <summary>The room's title for a customer ("Bogshoppen · Anna").</summary>
    public static string Title(string? name) => $"Bogshoppen · {(string.IsNullOrWhiteSpace(name) ? "din bunke" : name.Trim())}";
}
