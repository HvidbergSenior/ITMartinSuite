namespace ITMartinLager.Domain;

/// <summary>What the AI says a thing is after a person typed part of it (user 2026-11-19: "it is uncertain and i change text
/// or write something. ai need to find the correct one"). Empty text / null year = the AI does not know that part.</summary>
public sealed record Identified(string Kind, string Title, string Artist, string Series, string Number, int? Year, string Note);

/// <summary>One field where the AI's answer is not what the item has now.</summary>
public sealed record FieldChange(string Label, string Mine, string Ai);

/// <summary>Compares the AI's answer with the item and applies it on "Brug forslaget". Only what the AI is sure of counts:
/// an empty answer never wipes what the person wrote.</summary>
public static class ItemCorrection
{
    // User 2026-11-29 ("<unknown artist> ... when asking ai"): the AI sometimes writes a placeholder instead of leaving a field empty.
    // A placeholder counts as "does not know" - never a suggestion, never saved. Real names like "Unknown Gender" stay.
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "unknown", "unknown artist", "unknown author", "unknown title", "ukendt", "ukendt kunstner", "ukendt forfatter",
        "ukendt titel", "ulæselig", "ulæseligt", "n/a", "na", "none", "null", "?", "-", "–"
    };

    // User 2026-11-29: "ai can suggest year as the price mark like 1900 -> because it costs 19,00". A year before the kind even
    // existed is a misread price or number - dropped, never suggested.
    private static readonly Dictionary<string, int> FirstYear = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CD"] = 1982, ["DVD"] = 1996, ["Blu-ray"] = 2006, ["VHS"] = 1976, ["Computerspil"] = 1975,
        ["Anders And-blad"] = 1949, ["Jumbobog"] = 1968, ["Superhelteblad"] = 1938,
    };

    public static int? PlausibleYear(int? year, string kind) =>
        year is not { } y || y < 1450 || y > DateTime.UtcNow.Year + 1 ? null
        : FirstYear.TryGetValue(kind.Trim(), out var first) && y < first ? null : y;

    private static string Clean(string s)
    {
        var t = s.Trim();
        if (t.Length >= 2 && ((t[0] == '<' && t[^1] == '>') || (t[0] == '[' && t[^1] == ']') || (t[0] == '(' && t[^1] == ')'))) return "";
        return Placeholders.Contains(t) ? "" : t;
    }

    public static List<FieldChange> Changes(Item item, Identified ai)
    {
        var list = new List<FieldChange>();
        void Add(string label, string mine, string theirs)
        {
            theirs = Clean(theirs);
            if (theirs != "" && !string.Equals(mine.Trim(), theirs, StringComparison.OrdinalIgnoreCase))
                list.Add(new FieldChange(label, mine.Trim(), theirs));
        }
        Add("Type", item.Kind, ai.Kind);
        Add("Titel", item.Title, ai.Title);
        Add("Kunstner / forfatter", item.Artist, ai.Artist);
        Add("Serie / blad", item.Series, ai.Series);
        Add("Nummer", item.Number, ai.Number);
        if (PlausibleYear(ai.Year, Clean(ai.Kind) != "" ? ai.Kind : item.Kind) is { } y && y != item.Year) list.Add(new FieldChange("År", item.Year?.ToString() ?? "", y.ToString()));
        return list;
    }

    public static void Apply(Item item, Identified ai)
    {
        static string Pick(string mine, string theirs) => Clean(theirs) is { Length: > 0 } t ? t : mine;
        if (Clean(ai.Kind) != "") item.Kind = Kinds.Normalise(ai.Kind);
        item.Title = Pick(item.Title, ai.Title);
        item.Artist = Pick(item.Artist, ai.Artist);
        item.Series = Pick(item.Series, ai.Series);
        item.Number = Pick(item.Number, ai.Number);
        if (PlausibleYear(ai.Year, item.Kind) is { } y) item.Year = y;
    }

    /// <summary>What the person has written so far, as the AI's starting point.</summary>
    public static string Typed(Item item) => string.Join("\n", new[]
    {
        ("Type", item.Kind), ("Titel", item.Title), ("Kunstner/forfatter", item.Artist), ("Serie/blad", item.Series),
        ("Nummer", item.Number), ("År", item.Year?.ToString() ?? ""), ("Note", item.Note),
    }.Where(f => f.Item2.Trim() != "").Select(f => $"{f.Item1}: {f.Item2.Trim()}"));
}
