using System.Text.Json.Serialization;
using ITMartin.Shared.UI.Kolibri;
using ITMartinElPriser.Domain;
using ITMartinMinElbil.Application;
using ITMartinMinElbil.Domain;
using ITMartinMinElbil.Infrastructure;

// MinElbil - 2026-12-03, the paid sibling of MinElpris ("so two paid apps"). Step 1 "Gennemskue et abonnement"
// (user 26.11: "choose what you have and your need. All factors for all subscriptions" - INSTEAD of calling the companies).
// Nothing is saved on the server: the answers live in the phone's own storage (localStorage), the server only calculates.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddKolibri(k =>
{
    k.Name = "MinElbil";
    k.KolibriName = "Kolibri Puls";
    k.Family = "puls";
    k.IconPath = "icon.svg";
    k.Tagline = "Hvilket ladeabonnement passer til dig? Alle regnet ud for dit år.";
    k.About =
    [
        "Find det ladeabonnement til din elbil, der er billigst for dig – uden at ringe rundt til selskaberne.",
        "Du fortæller, hvor bilen holder, og hvor meget du kører. Så regner MinElbil alle abonnementer ud for et helt år.",
    ];
    k.HowTo =
    [
        "Vælg, hvor bilen holder om natten: egen plads med eller uden ladeboks, foreningens lader eller ingen fast plads.",
        "Skriv, hvor mange km du kører om året, og vælg din bil. Vælg også, hvor meget du lader på lynladere på lange ture.",
        "Øverst står det billigste for dig. Under det står alle abonnementer med pris pr. år, installation, binding og hvor prisen kommer fra.",
        "Prisen hjemme er nattens elpris fra ElPriser. Du kan skrive din egen.",
        "Står der Pris skal tjekkes, er prisen ældre end to måneder eller ikke bekræftet. Tjek den hos selskabet, før du skifter.",
        "Dine svar bliver kun gemt på din egen telefon.",
    ];
    k.Version = "2026.12";
    k.ThemeColor = "#0f1117";
    k.StaticPages = true;
});

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddMinElbilApplication();
builder.Services.AddMinElbilInfrastructure(builder.Configuration["MinElbil:ElPriserUrl"] ?? "https://elpriser.itmartin.dk");

var app = builder.Build();
app.MapKolibri();
app.UseStaticFiles();

var body = File.ReadAllText(Path.Combine(app.Environment.WebRootPath, "side.html"));
const string ThemeButton = """<button id="themeToggleBtn" class="k-btn k-btn-ghost k-btn-sm" type="button" title="Skift lys/mørk visning">Lys/mørk</button>""";
app.MapGet("/", (KolibriAppInfo info, HttpContext ctx) =>
{
    ctx.Response.Headers.CacheControl = "no-cache";
    return Results.Content($"""
        <!doctype html><html lang="da" data-family="{info.Family}"><head>
        <script>document.documentElement.setAttribute('data-theme', localStorage.getItem('minelbil_theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light'));</script>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
        <title>MinElbil</title><meta name="description" content="{info.Tagline}"><meta name="theme-color" content="{info.ThemeColor}">
        <link rel="stylesheet" href="/_content/ITMartin.Shared.UI/css/kolibri.css?v=4"><link rel="stylesheet" href="/app.css?v=1">
        <script src="/_content/ITMartin.Shared.UI/kolibri.js" defer></script><script src="/app.js?v=1" defer></script>
        <link rel="manifest" href="/manifest.webmanifest"><link rel="apple-touch-icon" href="/{info.IconPath.TrimStart('/')}"></head>
        <body>{KolibriStaticPages.Header(info, actions: ThemeButton)}<main class="k-main"><div class="k-content">{body}</div></main>{KolibriStaticPages.Footer(info)}</body></html>
        """, "text/html; charset=utf-8");
});

// What the page needs to start: cars, association operators, tonight's home price.
app.MapGet("/api/start", async (string? area, Subscriptions subs, CancellationToken ct) =>
{
    var s = await subs.StartAsync(area, ct);
    return Results.Ok(new
    {
        biler = s.Cars.Select(c => new { navn = c.Name, kwh = c.KwhPer100Km }),
        foreninger = s.Operators.Select(o => new { id = o.Id, navn = o.Name, kr = o.KrPerKwh, note = o.Note }),
        hjemKr = s.DefaultHomeKrPerKwh,
        nat = s.Night is null ? null : new { omraade = s.Night.Area, kr = Math.Round(s.Night.KrPerKwh, 2), dato = s.Night.Date, kilde = s.Night.Source },
    });
});

// All subscriptions for this person's year, cheapest first year first, + where the answer changes with km.
app.MapPost("/api/sammenlign", (Needs needs, Subscriptions subs) =>
{
    var r = subs.Compare(needs);
    object Opt(YearOption o) => new
    {
        id = o.Id, titel = o.Title, selskab = o.Company, slags = o.Kind,
        foersteAar = Math.Round(o.FirstYear), prAar = Math.Round(o.PerYear), prMd = Math.Round(o.PerYear / 12),
        gebyrAar = Math.Round(o.FeePerYear), engang = Math.Round(o.OneOff),
        krKwh = Math.Round(o.KrPerKwh, 2), kr100km = Math.Round(o.KrPer100Km, 1),
        linjer = o.Lines.Select(l => new { sted = ChargeComparer.SpotName(l.Spot), kwh = Math.Round(l.Kwh), krKwh = Math.Round(l.KrPerKwh, 2), kr = Math.Round(l.Kr), via = l.PaidVia }),
        note = o.Note, kilde = o.Source, tjekket = o.Checked, tjekPris = o.CheckPrice, giverBoks = o.GivesBox, problem = o.Problem,
    };
    return Results.Ok(new
    {
        kwhAar = Math.Round(r.KwhPerYear),
        km = r.Needs.KmPerYear,
        bedst = r.Best is null ? null : Opt(r.Best),
        spares = r.SavedVsNone is double d ? Math.Round(d) : (double?)null,
        muligheder = r.Options.Select(Opt),
        baand = r.Bands.Select(b => new { fra = b.FromKm, til = b.ToKm, id = b.Id, titel = b.Title }),
    });
});

app.Run();

// For API tests (WebApplicationFactory<Program>).
public partial class Program;
