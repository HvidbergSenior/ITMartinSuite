using ITMartinHjem.Domain;

namespace ITMartinHjem.Application;

/// <summary>Who they said yes to: ITMartin (all free apps) or Bogshoppen.</summary>
public enum CustomerOf { ITMartin, Bogshoppen }

public sealed record CustomerSignUp(string Email, string Name, CustomerOf Company, string App, string Source, string ConsentText, string Interests);

/// <summary>A free app as Kunder has it: NeedsCode = the extras need the kundenummer (ElPriser, Stem); false = open (Temperatur).</summary>
public sealed record FreeAppView(string Name, string Url, bool NeedsCode);

/// <summary>Error for the person, or Code = their kundenummer ("" when Kunder did not answer - it is mailed later).</summary>
/// <summary>Suggestion = the address they probably meant ("Mente du …?", Kunder 2026-10-29) - the form shows it as a button.</summary>
/// <summary>New = Kunder did not know the e-mail before (bogshoppen.dk logs only a new customer straight in, 2026-12-01).</summary>
public sealed record SignUpResult(string? Error, string Code = "", string Suggestion = "", bool New = false);

// The Kundekartotek lives in Kunder (2026-10-21, one list for all apps); Hjem signs people up and off through its API.
// The adapter keeps a sign-up in an outbox when Kunder is down, so the person is never turned away for that.
public interface ICustomerGateway
{
    /// <returns>Error for the person (Danish), or their kundenummer ("" when Kunder did not answer; the sign-up waits).</returns>
    Task<SignUpResult> SignUpAsync(CustomerSignUp signUp, CancellationToken ct = default);
    Task UnsubscribeAsync(string email, CancellationToken ct = default);
    /// <summary>The free apps Martin has switched on in Kunder.</summary>
    Task<IReadOnlyList<FreeAppView>> FreeAppsAsync(CancellationToken ct = default);
    /// <summary>What Bogshoppen's customers ticked and wrote - texts only, no names. Null when Kunder does not answer.</summary>
    Task<IReadOnlyList<string>?> BogshoppenWishesAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<string>?>(null);
}

// Martin's inbox (the chat in Svar): a new message there pushes to his phone, and his reply is mailed to the person.
public interface IOwnerInbox
{
    Task NewRequestAsync(string name, string email, string text, CancellationToken ct = default);
}

public sealed class Customers(ICustomerGateway kartotek, IOwnerInbox inbox, IMailSender mail, HjemOptions options, IAppLinkRepository? apps = null)
{
    public const string Unreachable = "Det kunne ikke gemmes lige nu – prøv igen om lidt, eller skriv til ITMartin@Mensa.dk.";

    /// <summary>The apps a sign-up gives (the ones Martin has switched on in Kunder).</summary>
    public Task<IReadOnlyList<FreeAppView>> FreeAppsAsync(CancellationToken ct = default) => kartotek.FreeAppsAsync(ct);

    private static IReadOnlyList<string>? _wishes;
    private static DateTime _wishesAt = DateTime.MinValue;

    /// <summary>"Det leder folk efter" on bogshoppen.dk. Asked at most every 10 minutes; while Kunder does not answer,
    /// the last answer is shown (null until the first one - the box then only shows the status text).</summary>
    public async Task<BogshoppenWishes.Summary?> BogshoppenWishesAsync(IEnumerable<string>? alsoWishes = null, CancellationToken ct = default)
    {
        if (DateTime.UtcNow - _wishesAt >= TimeSpan.FromMinutes(10))
        {
            if (await kartotek.BogshoppenWishesAsync(ct) is { } raw) { _wishes = raw; _wishesAt = DateTime.UtcNow; }
            else _wishesAt = DateTime.UtcNow - TimeSpan.FromMinutes(9);   // try again in a minute
        }
        // "Mine ønsker" count too (2026-11-19) - read fresh, they are in our own database.
        var all = (_wishes ?? []).Concat(alsoWishes ?? []).ToList();
        return all.Count == 0 && _wishes is null ? null : BogshoppenWishes.Summarize(all);
    }

    /// <summary>"Prøv gratis": customer in the Kundekartotek, the kundenummer by mail at once, a note in Martin's inbox.
    /// Needs the ticked consent and a free app. Topics/note = what they want help with (front page).</summary>
    public async Task<SignUpResult> RequestTrialAsync(string app, string? name, string? email, bool consent, IEnumerable<string>? topics = null, string? note = null, CancellationToken ct = default)
    {
        var e = (email ?? "").Trim().ToLowerInvariant();
        var n = (name ?? "").Trim();
        if (e.Length == 0) return new("Skriv din e-mail, så kan vi sende dig dit nummer.");
        if (e.Length > TrialRules.MaxEmail || n.Length > TrialRules.MaxName) return new("Navn eller e-mail er for lang.");
        if (!consent) return new("Sæt flueben, hvis du vil skrives op som interesseret – ellers kan du skrive til Martin i chatten.");
        var free = await kartotek.FreeAppsAsync(ct);
        if (!TrialRules.IsFree(app, free.Select(f => f.Name))) return new(TrialRules.NotFree);
        SignUpResult r;
        try { r = await kartotek.SignUpAsync(new(e, n, CustomerOf.ITMartin, app, TrialRules.Source(app), TrialRules.ConsentText, TrialRules.Interests(app, topics, note)), ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(Unreachable); }
        if (r.Error is not null) return r;
        await WelcomeAsync(n, e, r.Code, free, ct);
        await TellOwnerAsync("itmartin.dk", n, e, TrialRules.Interests(app, topics, note), r.Code, ct);
        await inbox.NewRequestAsync(n, e, r.Code != "" ? TrialRules.RequestMessage(app, e) : TrialRules.RequestMessageNoCode(app, e), ct);
        return r;
    }

    // The kundenummer by mail right away (best effort: it is also on the screen and in Kunder).
    private async Task WelcomeAsync(string name, string email, string code, IReadOnlyList<FreeAppView> free, CancellationToken ct)
    {
        if (code == "") return;
        // The same helpers as Hjælpershoppen shows (shown + woken by Martin + an address) - never one that is "kommer snart".
        var helpers = apps is null ? free.Where(f => f.NeedsCode).Select(f => f.Name)
            : (await apps.ShownAsync(ct)).Where(a => a.Awake && a.Url.StartsWith("http")).OrderBy(a => a.Sort).Select(a => a.Name);
        var (subject, body) = SignUpRules.WelcomeMail(name, code, helpers);
        await mail.SendAsync(email, subject, body, ct);
    }

    // A mail to Martin on every sign-up, both sites (best effort - the customer is already saved in Kunder).
    private async Task TellOwnerAsync(string site, string name, string email, string what, string code, CancellationToken ct)
    {
        var (subject, body) = SignUpRules.OwnerMail(site, name, email, what, code);
        await mail.SendAsync(options.OwnerEmail, subject, body, ct);
    }

    /// <summary>bogshoppen.dk "Sådan følger du med": customer for the live auctions, with what they collect. Needs the ticked consent.</summary>
    public async Task<SignUpResult> FollowBogshoppenAsync(string? name, string? email, IEnumerable<string> collects, string? note, bool consent, CancellationToken ct = default)
    {
        var e = (email ?? "").Trim().ToLowerInvariant();
        var n = (name ?? "").Trim();
        if (e.Length == 0) return new("Skriv din e-mail, så kan vi sende dig dit nummer.");
        if (e.Length > TrialRules.MaxEmail || n.Length > TrialRules.MaxName) return new("Navn eller e-mail er for lang.");
        if (!consent) return new("Sæt flueben, hvis du vil skrives op som interesseret.");
        SignUpResult r;
        try
        {
            r = await kartotek.SignUpAsync(new(e, n, CustomerOf.Bogshoppen, "bogshoppen.dk", BogshoppenRules.Source, BogshoppenRules.ConsentText,
                BogshoppenRules.Interests(collects, note)), ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(Unreachable); }
        if (r.Error is not null) return r;
        await WelcomeAsync(n, e, r.Code, await kartotek.FreeAppsAsync(ct), ct);
        await TellOwnerAsync("bogshoppen.dk", n, e, BogshoppenRules.Interests(collects, note), r.Code, ct);
        return r;
    }

    /// <returns>Null = unsubscribed (or was never on the list - same answer, so nobody can test which e-mails exist).</returns>
    public async Task<string?> UnsubscribeAsync(string? email, CancellationToken ct = default)
    {
        var e = (email ?? "").Trim().ToLowerInvariant();
        if (e.Length == 0 || !e.Contains('@')) return "Skriv den e-mail, du skrev dig op med.";
        try { await kartotek.UnsubscribeAsync(e, ct); return null; }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Unreachable; }
    }
}
