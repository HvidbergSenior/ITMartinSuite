using ITMartinVarer.Contracts;

namespace ITMartinHjem.Application;

/// <summary>One thing a customer put in a package on bogshoppen.dk.</summary>
/// Count = how many: 1 for one thing; a whole pack (25, 10 ...) from a counted pile ("Blandede ..." - user 2026-11-28: "i dont sell
/// lots... Still the 100 kr rule": the pile is only the stock the packs are taken from).
/// Keep = the buyer locked it before "Bland igen" (user 2026-11-30: "say three new like shuffle. And keep on one of them").
public sealed record PackPick(int Id, string Line, string Deal, int Count = 1, bool Keep = false);

/// <summary>One package being filled: its deal, the things picked, and how far it is.</summary>
public sealed record PackProgress(ShopDeal Deal, List<PackPick> Picks)
{
    // Julekalenderen (2026-11-30): today's offer can put more in the pack for the same price.
    public int Size => JulCalendar.Count(Deal, ITMartinHjem.Domain.Dk.Today);
    public int Pieces => Picks.Sum(p => Math.Max(1, p.Count));
    public int Full => Pieces / Size;
    public int Missing => Pieces % Size == 0 ? 0 : Size - Pieces % Size;
    /// <summary>Full packs at the pack price, the rest at the piece price.</summary>
    public int Kr => Full * Deal.Steps[0].Kr + (Pieces % Size) * JulCalendar.PieceKr(Deal, ITMartinHjem.Domain.Dk.Today);
    public bool OnOffer => JulCalendar.OnOffer(Deal, ITMartinHjem.Domain.Dk.Today);
}

// "Læg i pakke" (user 2026-11-28: "they should be able to click and add to the packages"): bogshoppen.dk is not a webshop
// (no basket, 2026-10-29) - the picked things go to Martin as ONE chat message with name and mail/phone, like "Skriv til os".
public static class PackPicks
{
    public const int Max = 100;

    /// <summary>A counted pile ("Blandede Anders And-blade") - picked a whole pack at a time.</summary>
    public static bool IsPile(string line) => line.StartsWith("Blandede ", StringComparison.OrdinalIgnoreCase);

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
            lines.Add($"{p.Deal.Name}{(p.OnOffer ? $" – DAGENS TILBUD {p.Size} for {p.Deal.Steps[0].Kr} kr" : "")} – {p.Pieces} stk. = {p.Kr} kr" + (p.Missing > 0 ? $" (mangler {p.Missing} for en hel pakke)" : ""));
            lines.AddRange(p.Picks.Select(x => $"• {x.Line}{(x.Count > 1 ? $" × {x.Count}" : "")} (nr. {x.Id})"));
        }
        lines.Add("");
        lines.Add($"I alt {Progress(picks).Sum(p => p.Kr)} kr. Kontakt: {contact}");
        return string.Join("\n", lines);
    }
}

public sealed class PackOrderUseCases(ChatUseCases chat)
{
    /// <summary>Sends the package to Martin. Null when sent, else why not (in Danish, for the page). Only a logged-in customer
    /// orders (user 2026-11-30: "they need to login with the 8 customernumbers ... to order") - the number says who it is in Kunder;
    /// name and mail/phone are extra and may be left out.</summary>
    public async Task<string?> SendAsync(string visitorKey, string customer, string name, string contact, IReadOnlyList<PackPick> picks)
    {
        if (customer.Length != 8 || !customer.All(char.IsDigit)) return "Log ind med dit nummer (8 cifre) for at bestille.";
        var ok = picks.Where(p => PackPicks.Pickable(p.Deal)).Take(PackPicks.Max).ToList();
        if (ok.Count == 0) return "Læg mindst én ting i pakken først.";
        var who = string.IsNullOrWhiteSpace(name) ? $"Kunde {ITMartinHjem.Domain.SignUpRules.Show(customer)}" : name.Trim();
        var reach = $"kundenummer {ITMartinHjem.Domain.SignUpRules.Show(customer)}" + (string.IsNullOrWhiteSpace(contact) ? "" : $", {contact.Trim()}");
        await chat.VisitorWritesAsync(visitorKey, who, PackPicks.Message(ok, reach), contact.Contains('@') ? contact.Trim() : "");
        return null;
    }
}
