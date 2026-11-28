using ITMartinVarer.Contracts;

namespace ITMartinHjem.Application;

/// <summary>One thing a customer put in a package on bogshoppen.dk.</summary>
public sealed record PackPick(int Id, string Line, string Deal);

/// <summary>One package being filled: its deal, the things picked, and how far it is.</summary>
public sealed record PackProgress(ShopDeal Deal, List<PackPick> Picks)
{
    public int Size => Deal.Steps[0].Count;
    public int Full => Picks.Count / Size;
    public int Missing => Picks.Count % Size == 0 ? 0 : Size - Picks.Count % Size;
    /// <summary>Full packs at the pack price, the rest at the piece price.</summary>
    public int Kr => Full * Deal.Steps[0].Kr + (Picks.Count % Size) * Deal.PieceKr;
}

// "Læg i pakke" (user 2026-11-28: "they should be able to click and add to the packages"): bogshoppen.dk is not a webshop
// (no basket, 2026-10-29) - the picked things go to Martin as ONE chat message with name and mail/phone, like "Skriv til os".
public static class PackPicks
{
    public const int Max = 100;

    /// <summary>A thing can go in a package when it is in a 100 kr pack deal.</summary>
    public static bool Pickable(string deal) => ShopDeals.Named(deal) is { EveryPrice: true };

    public static List<PackProgress> Progress(IEnumerable<PackPick> picks) =>
        picks.Where(p => Pickable(p.Deal)).GroupBy(p => p.Deal)
            .Select(g => new PackProgress(ShopDeals.Named(g.Key)!, g.ToList())).ToList();

    /// <summary>The message Martin gets: each package with its things (nr. = Lager's number) and the price.</summary>
    public static string Message(IReadOnlyList<PackPick> picks, string contact)
    {
        var lines = new List<string> { "Pakke-bestilling fra bogshoppen.dk" };
        foreach (var p in Progress(picks))
        {
            lines.Add("");
            lines.Add($"{p.Deal.Name} – {p.Picks.Count} stk. = {p.Kr} kr" + (p.Missing > 0 ? $" (mangler {p.Missing} for en hel pakke)" : ""));
            lines.AddRange(p.Picks.Select(x => $"• {x.Line} (nr. {x.Id})"));
        }
        lines.Add("");
        lines.Add($"I alt {Progress(picks).Sum(p => p.Kr)} kr. Kontakt: {contact}");
        return string.Join("\n", lines);
    }
}

public sealed class PackOrderUseCases(ChatUseCases chat)
{
    /// <summary>Sends the package to Martin. Null when sent, else why not (in Danish, for the page).</summary>
    public async Task<string?> SendAsync(string visitorKey, string name, string contact, IReadOnlyList<PackPick> picks)
    {
        var ok = picks.Where(p => PackPicks.Pickable(p.Deal)).Take(PackPicks.Max).ToList();
        if (ok.Count == 0) return "Læg mindst én ting i pakken først.";
        if (string.IsNullOrWhiteSpace(name)) return "Skriv dit navn.";
        if (string.IsNullOrWhiteSpace(contact)) return "Skriv din mail eller dit telefonnummer, så vi kan svare dig.";
        await chat.VisitorWritesAsync(visitorKey, name.Trim(), PackPicks.Message(ok, contact.Trim()),
            contact.Contains('@') ? contact.Trim() : "");
        return null;
    }
}
