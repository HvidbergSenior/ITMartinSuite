using ITMartinVarer.Contracts;

namespace ITMartinLager.Domain;

/// <summary>Særlige varer spotted on the photo (user 2026-12-02, Pratchett "Maskarade" printed for "Maskerade": "how to get
/// prices on the ones with misspelling ... i need to use my vareinfo"). A title spelled differently from the work's known
/// title, or a note the reader wrote as "Fejltryk", "Trykvariant" or "Signeret", marks the thing rare: out of every pack,
/// into Vurdering for a person (and Rico, chef for Særlige varer). The price search keeps the title as printed, so it
/// looks for the misspelled version itself.</summary>
public static class SpecialEditions
{
    /// <summary>The reader's own words for a special copy (ClaudeCoverReader: "Signeret", "Fejltryk", "Trykvariant").</summary>
    public static readonly string[] Marks = ["Fejltryk", "Trykvariant", "Signeret"];

    public const string MisprintPrefix = "Mulig fejltryk";

    /// <summary>Why this copy is special, or null. A known title only counts when it really differs from the printed one
    /// (letters and digits, not case, spaces or punctuation).</summary>
    public static string? Reason(string title, string knownTitle, string note)
    {
        var known = (knownTitle ?? "").Trim();
        if (known != "" && (title ?? "").Trim() != "" && Item.TitleKey(known) != Item.TitleKey(title!))
            return $"{MisprintPrefix}: trykt »{title!.Trim()}«, kendt titel »{known}«";
        var text = (note ?? "").ToLowerInvariant();
        var mark = Marks.FirstOrDefault(m =>
        {
            var w = m.ToLowerInvariant();
            // "ikke signeret", "usigneret", "intet fejltryk" are not marks.
            return text.Contains(w) && !text.Contains("ikke " + w) && !text.Contains("u" + w) && !text.Contains("intet " + w) && !text.Contains("ingen " + w);
        });
        return mark is null ? null : $"Særlig udgave: {mark}";
    }

    /// <summary>Marks a newly read thing rare and says why in its note (once).</summary>
    public static void Apply(Item item, Found f)
    {
        if (Reason(f.Title, f.KnownTitle, f.Note) is not { } reason) return;
        item.Rare = true;
        if (!item.Note.Contains(reason, StringComparison.OrdinalIgnoreCase))
            item.Note = (item.Note + " " + reason).Trim();
    }
}
