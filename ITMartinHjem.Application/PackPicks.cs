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
    public int Missing => PackPricing.Missing(Deal, Pieces, ITMartinHjem.Domain.Dk.Today);
    /// <summary>Full packs at the pack price, the rest at the piece price (shared with Salg, 2026-12-01).</summary>
    public int Kr => PackPricing.Kr(Deal, Pieces, ITMartinHjem.Domain.Dk.Today);
    public bool OnOffer => JulCalendar.OnOffer(Deal, ITMartinHjem.Domain.Dk.Today);
}

// "Læg i pakke" (user 2026-11-28: "they should be able to click and add to the packages"): bogshoppen.dk is not a webshop
// (no basket, 2026-10-29) - the picked things go to Martin as ONE chat message with name and mail/phone, like "Skriv til os".
public static class PackPicks
{
    public const int Max = 100;

    private static readonly System.Globalization.CultureInfo Da = new("da-DK");

    /// <summary>"tirsdag 8. december kl. 11.05" - when a reservation ends, in Danish.</summary>
    public static string When(DateTime local) => local.ToString("dddd d. MMMM 'kl.' HH.mm", Da);

    /// <summary>A counted pile ("Blandede Anders And-blade") - picked a whole pack at a time.</summary>
    public static bool IsPile(string line) => line.StartsWith("Blandede ", StringComparison.OrdinalIgnoreCase);

    /// <summary>A thing can go in a package when it is in a 100 kr pack deal.</summary>
    public static bool Pickable(string deal) => ShopDeals.Named(deal) is { EveryPrice: true };

    public static List<PackProgress> Progress(IEnumerable<PackPick> picks) =>
        picks.Where(p => Pickable(p.Deal)).GroupBy(p => p.Deal)
            .Select(g => new PackProgress(ShopDeals.Named(g.Key)!, g.ToList())).ToList();

    /// <summary>Each package with its things (nr. = Lager's number) and the price - in Martin's message and the customer's mail.</summary>
    public static List<string> Lines(IReadOnlyList<PackPick> picks)
    {
        var lines = new List<string>();
        foreach (var p in Progress(picks))
        {
            if (lines.Count > 0) lines.Add("");
            lines.Add($"{p.Deal.Name}{(p.OnOffer ? $" – DAGENS TILBUD {p.Size} for {p.Deal.Steps[0].Kr} kr" : "")} – {p.Pieces} stk. = {p.Kr} kr" + (p.Missing > 0 ? $" (mangler {p.Missing} for en hel pakke)" : ""));
            lines.AddRange(p.Picks.Select(x => $"• {x.Line}{(x.Count > 1 ? $" × {x.Count}" : "")} (nr. {x.Id})"));
        }
        return lines;
    }

    /// <summary>The message Martin gets: each package with its things and the price.</summary>
    public static string Message(IReadOnlyList<PackPick> picks, string contact)
    {
        var lines = new List<string> { "Lagt til side på bogshoppen.dk", "" };
        lines.AddRange(Lines(picks));
        lines.Add("");
        lines.Add($"I alt {Progress(picks).Sum(p => p.Kr)} kr. Kontakt: {contact}");
        return string.Join("\n", lines);
    }
}

/// <summary>What happened to "Send pakken til os": Error null = held until Until (local time); Gone = things another customer
/// got first (the page takes them out of the pack).</summary>
public sealed record PackOrderResult(string? Error, DateTime? Until = null, int Reservation = 0, IReadOnlyList<int>? Gone = null, string? Room = null)
{
    public bool Ok => Error is null;
}

/// <summary>Sign-ups per address in this process (PackJoinRules.MaxPerHour). One instance for the site.</summary>
public sealed class SignUpThrottle(TimeProvider clock)
{
    private readonly Dictionary<string, List<DateTime>> _seen = [];

    /// <summary>True and counted when this address may sign up once more.</summary>
    public bool TryTake(string address)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        lock (_seen)
        {
            if (_seen.Count > 10_000) foreach (var k in _seen.Where(x => x.Value.All(t => now - t >= ITMartinHjem.Domain.PackJoinRules.Window)).Select(x => x.Key).ToList()) _seen.Remove(k);
            var list = _seen.TryGetValue(address, out var l) ? l : _seen[address] = [];
            list.RemoveAll(t => now - t >= ITMartinHjem.Domain.PackJoinRules.Window);
            if (!ITMartinHjem.Domain.PackJoinRules.Allowed(list, now)) return false;
            list.Add(now);
            return true;
        }
    }
}

/// <summary>"Få dit nummer" in Din pakke. LoggedIn = a new customer, log them in with Code; else Message says what happens.</summary>
public sealed record PackJoinResult(string Code, bool LoggedIn, string? Message);

public sealed class PackOrderUseCases(ChatUseCases chat, IShopGateway shop, Customers customers, SignUpThrottle throttle, ICustomerNotifier notifier,
    ISnakRooms snak)
{
    /// <summary>A new customer from Din pakke: kundenummer from Kunder (welcome mail + Martin told, as every sign-up). Only a
    /// NEW e-mail is logged straight in; a known one gets its number by mail again.</summary>
    public async Task<PackJoinResult> JoinAsync(string? name, string? email, bool consent, string address, CancellationToken ct = default)
    {
        if (ITMartinHjem.Domain.PauseRules.Closed(ITMartinHjem.Domain.Dk.Today)) return new("", false, ITMartinHjem.Domain.PauseRules.Message);
        if (!throttle.TryTake(address)) return new("", false, ITMartinHjem.Domain.PackJoinRules.TooMany);
        var r = await customers.FollowBogshoppenAsync(name, email, [], ITMartinHjem.Domain.PackJoinRules.Note, consent, ct);
        if (r.Error is not null) return new("", false, r.Error);
        if (r.Code == "") return new("", false, ITMartinHjem.Domain.PackJoinRules.Waiting);
        return r.New ? new(r.Code, true, null) : new("", false, ITMartinHjem.Domain.PackJoinRules.Known);
    }

    /// <summary>Holds the package for the customer for 7 days in Salg (the terms promise it, 2026-12-01), then tells Martin
    /// in the chat. Only a logged-in customer orders (user 2026-11-30: "they need to login with the 8 customernumbers ... to
    /// order") - the number says who it is in Kunder; name and mail/phone are extra and may be left out. Nothing is held and
    /// nothing is sent when Salg does not answer.</summary>
    public async Task<PackOrderResult> SendAsync(string visitorKey, string customer, string name, string contact, IReadOnlyList<PackPick> picks)
    {
        if (ITMartinHjem.Domain.PauseRules.Closed(ITMartinHjem.Domain.Dk.Today)) return new(ITMartinHjem.Domain.PauseRules.Message);
        if (customer.Length != 8 || !customer.All(char.IsDigit)) return new("Log ind med dit nummer (8 cifre) for at bestille.");
        var ok = picks.Where(p => PackPicks.Pickable(p.Deal)).Take(PackPicks.Max).ToList();
        if (ok.Count == 0) return new("Læg mindst én ting i pakken først.");
        var kr = PackPicks.Progress(ok).Sum(p => p.Kr);
        ShopReserveAnswer held;
        try
        {
            held = await shop.ReserveAsync(new ShopReserve(customer, name.Trim(), contact.Trim(), kr,
                ok.Select(p => new ShopReserveLine(p.Id, Math.Max(1, p.Count))).ToList()));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(ShopUseCases.Unreachable); }
        if (!held.Ok) return new(held.Error ?? "Det gik ikke – prøv igen om lidt.", Gone: held.Gone ?? []);
        var until = held.Until is { } u ? ITMartinHjem.Domain.Dk.Local(u) : (DateTime?)null;
        var who = string.IsNullOrWhiteSpace(name) ? $"Kunde {ITMartinHjem.Domain.SignUpRules.Show(customer)}" : name.Trim();
        var reach = $"kundenummer {ITMartinHjem.Domain.SignUpRules.Show(customer)}" + (string.IsNullOrWhiteSpace(contact) ? "" : $", {contact.Trim()}");
        var message = PackPicks.Message(ok, reach) + $"\n\nHoldt til {(until is { } d ? PackPicks.When(d) : "om 7 dage")} (nr. {held.OrderId}). "
            + "Bunken står øverst i rummet – I kan begge tage ting ud, og Martin skriver hvor og hvornår.";
        // The customer's own room (2026-12-01, "a vendor at a loppemarked"): the pile + the talk in one place. Martin's phone gets
        // the push from Snak. Only when Snak is not there, the old chat on the site gets it.
        var room = await snak.CustomerRoomAsync("bogshoppen:" + customer, $"Bogshoppen · {who}", who, message);
        if (room is null) await chat.VisitorWritesAsync(visitorKey, who, message, contact.Contains('@') ? contact.Trim() : "");
        // The customer's own copy, through Kunder (it holds the e-mail behind the number) - best effort, the order is saved.
        try
        {
            var (subject, body) = ITMartinHjem.Domain.PackJoinRules.Confirmation(customer, held.OrderId,
                until is { } t ? PackPicks.When(t) : "om 7 dage", PackPicks.Lines(ok), kr, room);
            await notifier.NotifyAsync(customer, subject, body);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        return new(null, until, held.OrderId, Room: room);
    }
}
