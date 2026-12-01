using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ITMartin.Shared.UI.Kolibri;

/// <summary>
/// /om and /hjaelp as plain HTML for apps whose page is a static wwwroot/index.html (no Blazor router, so the
/// shared /kolibri/om and /kolibri/hjaelp components cannot run there). Same header, footer, family and texts as the
/// Blazor apps get. Switch on with <c>k.StaticPages = true</c>; <see cref="Header"/> and <see cref="Footer"/> give the
/// same markup for the app's own index.html.
/// </summary>
public static class KolibriStaticPages
{
    internal static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/om", (KolibriAppInfo info) => Results.Content(Page(info, info.T("Om ", "About ") + info.Name, Om(info)), "text/html; charset=utf-8"))
            .AllowAnonymous();
        app.MapGet("/hjaelp", (KolibriAppInfo info) => Results.Content(Page(info, info.T("Noget virker ikke?", "Something not working?"), Hjaelp(info)), "text/html; charset=utf-8"))
            .AllowAnonymous();
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);

    /// <summary>The ONE "Tilbage" (user 2026-11-12: Snak's was different, and it should go back to where you came from, fx
    /// itmartin.dk): bottom, centred, back in the browser history - the app's front page only when there is nothing to go back to.
    /// The same markup as KolibriOm/KolibriHjaelp.</summary>
    public const string BackScript = "if(document.referrer&&history.length>1){history.back();return false}";

    private static string BackButton(KolibriAppInfo info) =>
        $"""<p class="k-center"><a class="k-btn" href="/" onclick="{BackScript}">{E(info.T("Tilbage", "Back"))}</a></p>""";

    /// <param name="actions">Raw HTML for the right side (like KolibriHeader's ChildContent), e.g. the Lys/Mørk button.</param>
    public static string Header(KolibriAppInfo info, string? title = null, string actions = "") =>
        $"""<header class="k-header"><div class="k-header-in"><a href="https://itmartin.dk/" title="Til ITMartin.dk" style="display:flex;flex:none"><img class="k-logo-brand" src="/_content/ITMartin.Shared.UI/itmartin-logo.png" alt="ITMartin – til forsiden"></a><a href="/" style="display:flex;align-items:center;gap:10px;text-decoration:none;color:inherit;min-width:0"><div class="k-brand"><b>{E(title ?? info.Name)}</b>{(info.KolibriName.Length > 0 ? $"<span>{E(info.KolibriName)}</span>" : "")}</div></a>{(actions.Length > 0 ? $"<div class=\"k-header-actions\">{actions}</div>" : "")}</div></header>""";

    public static string Footer(KolibriAppInfo info) =>
        $"""<footer class="k-footer"><span>&copy; {DateTime.Now.Year} ITMartin · {E(info.T("Den digitale kolibri", "The digital hummingbird"))}</span> <a href="/om">{E(info.T("Om", "About"))} {E(info.Name)}</a> <a href="#k-install" class="k-footer-install">{E(info.T("Læg på telefonen", "Add to phone"))}</a> <a href="/hjaelp">{E(info.T("Noget virker ikke?", "Something not working?"))}</a> <a href="https://itmartin.dk/vilkaar" target="_blank" rel="noopener">{E(info.T("Vilkår & privatliv", "Terms & privacy"))}</a></footer>""";

    /// <summary>
    /// A whole Kolibri page around <paramref name="body"/> for pages that must render without Blazor - a login before the
    /// circuit exists (MinElpris /login, /opret, 2026-12-01). Same header, footer and kolibri.css as every other page;
    /// no "Tilbage" button (a login page has nowhere to go back to).
    /// </summary>
    public static string Shell(KolibriAppInfo info, string title, string body, string manifest = "/manifest.webmanifest", string extraHead = "") => $"""
        <!doctype html><html lang="{E(info.Language)}" data-family="{E(info.Family)}"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover"><title>{E(title)} – {E(info.Name)}</title>
        <link rel="stylesheet" href="/_content/ITMartin.Shared.UI/css/kolibri.css"><script src="/_content/ITMartin.Shared.UI/kolibri.js" defer></script>
        <link rel="manifest" href="{E(manifest)}"><link rel="apple-touch-icon" href="/{E(info.IconPath.TrimStart('/'))}">{extraHead}</head>
        <body>{Header(info)}<div class="k-main"><div class="k-content">
        {body}</div></div>{Footer(info)}</body></html>
        """;

    private static string Page(KolibriAppInfo info, string title, string body) => $"""
        <!doctype html><html lang="{E(info.Language)}" data-family="{E(info.Family)}"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover"><title>{E(title)}</title>
        <link rel="stylesheet" href="/_content/ITMartin.Shared.UI/css/kolibri.css"><script src="/_content/ITMartin.Shared.UI/kolibri.js" defer></script>
        <link rel="manifest" href="/manifest.webmanifest"><link rel="apple-touch-icon" href="/{E(info.IconPath.TrimStart('/'))}"></head>
        <body>{Header(info, title)}<div class="k-main"><div class="k-content">
        {body}{BackButton(info)}</div></div>{Footer(info)}</body></html>
        """;

    // Show/hide (user 2026-11-12 "Show hide boxes"): every box under the name folds like in the Blazor apps (kolibri.js); only the head stays fixed.
    private static string Om(KolibriAppInfo info)
    {
        var sb = new StringBuilder();
        sb.Append($"""<section class="k-card" data-nofold><h1 class="k-card-title">{E(info.Name)}</h1>""");
        if (info.Tagline.Length > 0) sb.Append($"<p><b>{E(info.Tagline)}</b></p>");
        sb.Append("</section>");
        // "Formål" + "Sådan bruger du den" on every app, same words as the Blazor /om (user 2026-11-12).
        if (info.About.Length > 0)
        {
            sb.Append($"""<section class="k-card"><h2 class="k-card-title">{E(info.T("Formål", "Purpose"))}</h2>""");
            foreach (var p in info.About) sb.Append($"<p>{E(p)}</p>");
            sb.Append("</section>");
        }
        if (info.HowTo.Length > 0)
        {
            sb.Append($"""<section class="k-card"><h2 class="k-card-title">{E(info.T("Sådan bruger du den", "How to use it"))}</h2><ol>""");
            foreach (var s in info.HowTo) sb.Append($"<li>{E(s)}</li>");
            sb.Append("</ol></section>");
        }
        sb.Append($"""<section class="k-card"><h2 class="k-card-title">{E(info.T("Kontakt", "Contact"))}</h2><p>{E(info.ContactName)}<br>{E(info.ContactMail)} · {E(info.ContactPhone)}</p><p class="k-muted">{E(info.T("Version", "Version"))} {E(info.Version)}</p></section>""");
        return sb.ToString();
    }

    private static string Hjaelp(KolibriAppInfo info) => $"""
        <section class="k-card" data-nofold><h1 class="k-card-title">{E(info.T("Noget virker ikke?", "Something not working?"))}</h1>
        <p class="k-help">{E(info.T("Skriv hvad du prøvede, og hvad der skete. Beskeden går direkte til Martin.", "Write what you tried and what happened. The message goes straight to Martin."))}</p>
        <form id="k-hj" method="post" action="/api/hjaelp">
        <input type="hidden" name="page" value="/hjaelp">
        <label class="k-label" for="k-hj-text">{E(info.T("Hvad skete der?", "What happened?"))}</label>
        <textarea class="k-textarea" id="k-hj-text" name="text" rows="5" required></textarea>
        <label class="k-label" for="k-hj-name">{E(info.T("Dit navn (valgfrit)", "Your name (optional)"))}</label>
        <input class="k-input" id="k-hj-name" name="name">
        <label class="k-label" for="k-hj-contact">{E(info.T("Mail eller telefon, hvis du vil have svar", "Mail or phone if you want an answer"))}</label>
        <input class="k-input" id="k-hj-contact" name="contact">
        <button class="k-btn k-btn-primary k-mt" type="submit">{E(info.T("Send", "Send"))}</button>
        <p class="k-muted" id="k-hj-ok" hidden>{E(info.T("Tak – beskeden er sendt.", "Thank you – the message is sent."))}</p>
        </form></section>
        <section class="k-card" data-nofold><h2 class="k-card-title">{E(info.T("Eller ring/skriv", "Or call/write"))}</h2><p>{E(info.ContactMail)} · {E(info.ContactPhone)}</p></section>
        """ + HjaelpScript;

    private const string HjaelpScript = """
        <script>document.getElementById('k-hj').addEventListener('submit',async function(e){e.preventDefault();await fetch('/api/hjaelp',{method:'POST',body:new FormData(this)});this.reset();document.getElementById('k-hj-ok').hidden=false;});</script>
        """;
}
