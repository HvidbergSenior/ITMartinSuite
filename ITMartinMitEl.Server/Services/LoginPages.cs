using ITMartinMitEl.Domain;
using ITMartinMitEl.Application;
using ITMartinMitEl.Infrastructure;
using System.Net;
using ITMartin.Shared.UI.Kolibri;

namespace ITMartinMitEl.Server.Services;

/// <summary>
/// The pages that exist before anyone is signed in. Plain html on purpose: they must render without the Blazor circuit,
/// which needs the login they are asking for. Since 2026-12-01 (prod plan step 4) inside the shared Kolibri shell - same
/// ITMartin header, footer, kolibri.css and app.css as the app itself, k-card / k-label / k-input / k-btn.
/// </summary>
public static class LoginPages
{
    /// <summary>Set once at startup (Program) - the app's name, family and footer texts.</summary>
    public static KolibriAppInfo Info { get; set; } = null!;
    public static string SignIn(string? error, string? notice, string email) => Page(
        title: "Log ind",
        body: $"""
        <form method="post" action="/login">
            <h1 class="k-card-title">MinElpris</h1>
            <p class="k-muted">Dit forbrug, dine apparater, din regning.</p>
            {Message(error, notice)}
            <label class="k-label" for="email">Mail</label>
            <input class="k-input" id="email" type="email" name="email" value="{Escape(email)}" autocomplete="username" required autofocus>
            <label class="k-label" for="password">Adgangskode</label>
            <input class="k-input" id="password" type="password" name="password" autocomplete="current-password" required>
            <button class="k-btn k-btn-primary k-btn-block k-mt" type="submit">Log ind</button>
            <p class="k-muted k-center">Ny her? <a href="/opret">Opret en konto</a></p>
            <p class="k-muted k-center">Bare priserne? <a href="https://elpriser.itmartin.dk">ElPriser</a> er gratis og åben for alle.</p>
            <p class="k-muted k-center"><a href="/glemt">Glemt adgangskoden?</a></p>
        </form>
        """);

    // "Glemt adgangskoden?" (2026-11-24): the page says what happens and what to do next - the same answer whether or not
    // the mail has an account, so nobody can use it to find out who is a customer.
    public static string Forgot(bool sent, bool mailOff, string email) => Page(
        title: "Glemt adgangskode",
        body: $"""
        <form method="post" action="/glemt">
            <h1 class="k-card-title">Glemt adgangskoden?</h1>
            <p class="k-muted">Skriv din mail. Så sender vi et link, hvor du vælger en ny adgangskode.</p>
            {(sent ? Message(null, "Tjek din mail. Har du en konto med den mail, får du et link om et øjeblik. Linket virker i 1 time. Kig også i spam/uønsket post.") : "")}
            {(mailOff ? Message("Vi kan ikke sende mail lige nu. Skriv til ITMartin@Mensa.dk eller ring 31 19 47 30, så hjælper Martin dig.", null) : "")}
            <label class="k-label" for="email">Mail</label>
            <input class="k-input" id="email" type="email" name="email" value="{Escape(email)}" autocomplete="username" required autofocus>
            <button class="k-btn k-btn-primary k-btn-block k-mt" type="submit">Send link</button>
            <p class="k-muted k-center"><a href="/login">Tilbage til log ind</a></p>
            <p class="k-muted small">Ingen mail efter 5 minutter? Skriv til <a href="mailto:ITMartin@Mensa.dk">ITMartin@Mensa.dk</a> eller ring 31 19 47 30.</p>
        </form>
        """);

    public static string Reset(string token, bool linkWorks, string? error) => !linkWorks
        ? Page(title: "Linket virker ikke", body: $"""
            <form method="get" action="/glemt">
                <h1 class="k-card-title">Linket virker ikke længere</h1>
                <p class="k-muted">Et link til ny adgangskode holder 1 time og kan kun bruges én gang.</p>
                <button class="k-btn k-btn-primary k-btn-block k-mt" type="submit">Bed om et nyt link</button>
                <p class="k-muted k-center"><a href="/login">Tilbage til log ind</a></p>
            </form>
            """)
        : Page(title: "Ny adgangskode", body: $"""
            <form method="post" action="/nulstil">
                <h1 class="k-card-title">Vælg ny adgangskode</h1>
                <p class="k-muted">Skriv den samme adgangskode to gange. Bagefter logger du ind med den.</p>
                {Message(error, null)}
                <input type="hidden" name="t" value="{Escape(token)}">
                <label class="k-label" for="password">Ny adgangskode (mindst {AccountService.MinPasswordLength} tegn)</label>
                <input class="k-input" id="password" type="password" name="password" autocomplete="new-password" required minlength="{AccountService.MinPasswordLength}" autofocus>
                <label class="k-label" for="repeat">Skriv den igen</label>
                <input class="k-input" id="repeat" type="password" name="repeat" autocomplete="new-password" required minlength="{AccountService.MinPasswordLength}">
                <button class="k-btn k-btn-primary k-btn-block k-mt" type="submit">Gem ny adgangskode</button>
            </form>
            """);

    // needsCode: sign-up is by invitation (MitEl:SignupCode set) - user 2026-10-09, MinElpris is the paid app.
    public static string Register(string? error, string email, bool needsCode = false) => Page(
        title: "Opret konto",
        body: $"""
        <form method="post" action="/opret">
            <h1 class="k-card-title">Opret konto</h1>
            <p class="k-muted">Din egen side med dit forbrug. Dine tal er kun dine.</p>
            {Message(error, null)}
            {(needsCode ? """
            <label class="k-label" for="code">Dit kundenummer</label>
            <input class="k-input" id="code" name="code" autocomplete="off" inputmode="numeric" placeholder="fx 1234 5678" required>
            <p class="k-muted small">Prisen på MinElpris aftaler vi sammen – den afhænger af, hvad du vil bruge den til. Intet abonnement. Skriv eller ring til Martin (31 19 47 30), så slår han den til på dit kundenummer. Den gratis ElPriser kan alle bruge: <a href="https://elpriser.itmartin.dk">elpriser.itmartin.dk</a></p>
            """ : "")}
            <label class="k-label" for="name">Dit navn</label>
            <input class="k-input" id="name" name="name" autocomplete="name">
            <label class="k-label" for="email">Mail</label>
            <input class="k-input" id="email" type="email" name="email" value="{Escape(email)}" autocomplete="username" required>
            <label class="k-label" for="password">Adgangskode (mindst {AccountService.MinPasswordLength} tegn)</label>
            <input class="k-input" id="password" type="password" name="password" autocomplete="new-password" required minlength="{AccountService.MinPasswordLength}">
            <label class="k-label" for="home">Hvad skal hjemmet hedde?</label>
            <input class="k-input" id="home" name="home" placeholder="Mit hjem">
            <button class="k-btn k-btn-primary k-btn-block k-mt" type="submit">Opret konto</button>
            <p class="k-muted k-center">Har du allerede en konto? <a href="/login">Log ind</a></p>
            <p class="k-muted small">Vi gemmer kun det, du selv taster, og det du henter fra din elmåler. Du kan slette hele kontoen igen under Konto.</p>
        </form>
        """);

    private static string Message(string? error, string? notice) =>
        error is { Length: > 0 } ? $"""<div class="k-alert k-alert-danger">{Escape(error)}</div>"""
        : notice is { Length: > 0 } ? $"""<div class="k-alert k-alert-ok">{Escape(notice)}</div>"""
        : "";

    // Every form is one Kolibri card (data-nofold: a login box never folds). The theme follows the phone like the app.
    private static string Page(string title, string body) => KolibriStaticPages.Shell(Info, title,
        $"""<section class="k-card login-card" data-nofold>{body}</section>""",
        manifest: "/manifest.json",
        extraHead: """
            <script>document.documentElement.setAttribute('data-theme', localStorage.getItem('mitel_theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'));</script>
            <link rel="icon" href="/icon.svg" type="image/svg+xml"><link rel="stylesheet" href="/app.css">
            """);

    private static string Escape(string? text) =>
        System.Net.WebUtility.HtmlEncode(text ?? "");
}
