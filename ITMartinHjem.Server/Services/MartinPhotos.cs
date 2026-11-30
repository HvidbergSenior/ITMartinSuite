namespace ITMartinHjem.Server.Services;

// Martin's photo in the head box on every itmartin.dk tab, changing by itself (user 2026-10-27: picked 6, 8, 9, 12, 13, 15, 17, 18,
// 20, 21 from his newest photos, "automatic change", "a little bigger and the other people can be there"). Square crops in
// wwwroot/martin/, metadata gone. Changes every minute - the prerender and the live render show the same one, so nothing jumps.
// Place = small text on top of the picture (user 2026-10-27: "a location description (short). Like Northside"); "" = no text.
// The photos have no GPS (Facebook strips it): the texts are Martin's own (2026-10-27).
public static class MartinPhotos
{
    public sealed record Photo(string Src, string Place);

    // "Mindes" (remembers), not "Minder" (reminds) - corrected 2026-10-30.
    public static readonly Photo Father = new("/martin/martin-20250917.jpg", "Mindes min far hvert år den 17/9 (han elskede lakridspiber og rødvin)");

    public static readonly IReadOnlyList<Photo> All =
    [
        new("/martin/martin-20250329.jpg", "TV2 koncert 2025"),
        new("/martin/martin-20250405.jpg", "Skitur 2025"),
        new("/martin/martin-20250502.jpg", "Eigil student 2025"),
        new("/martin/martin-20250721.jpg", "Familien på ferie 2025"),
        new("/martin/martin-20250724.jpg", "Sommerferie"),
        Father,
        new("/martin/martin-20251220.jpg", "Jeg tror på julemanden"),
        new("/martin/martin-20260210.jpg", "Min sten, der holder mig oppe – Vibz, ikke rødvin"),
        new("/martin/martin-20260604.jpg", "Northside 2026"),
        new("/martin/martin-20260605.jpg", "Northside 2026"),
    ];

    public static Photo Now => All[(int)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute % All.Count)];

    /// <summary>Front page: ONE photo of just Martin (user 2026-11-23: "I just want one picture showing me... The other like
    /// julemanden and lakridspibe should be in Om mig" - they are in the Om mig gallery). Cropped so nobody else is in it.</summary>
    public static readonly IReadOnlyList<Photo> Front =
    [
        new("/martin/martin-20250724-solo.jpg", ""),
        // User 2026-11-23 picked these from the demo gallery: "20180715 110420 is ok ... and this 6-Juli ... and the next December".
        new("/martin/martin-20180715.jpg", ""),
        new("/martin/martin-20220713.jpg", ""),   // a person behind the shoulder is blurred
        new("/martin/martin-20221224.jpg", ""),
    ];

    /// <summary>The front-page photo now - changes every minute, same for prerender and live render.</summary>
    public static Photo FrontNow => ITMartinHjem.Domain.JulRules.On(ITMartinHjem.Domain.Dk.Today) ? Jul
        : Front[(int)(DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute % Front.Count)];

    /// <summary>At Christmas the front shows this one (user 2026-11-30: "ITMartin can have a little christmas theme as well not too
    /// much ... For instance the picture with Jeg tror på julemanden").</summary>
    public static readonly Photo Jul = new("/martin/martin-20251220.jpg", "Jeg tror på julemanden");

    /// <summary>Personal photos only on Om mig and the Per pages (user 2026-11-23: "a little too personal ... in om mig instead").</summary>
    public static bool ShowOn(string? path)
    {
        var p = (path ?? "").Trim('/').ToLowerInvariant();
        // Om mig without photos since 2026-11-30 (user: "fjern billeder af mig"); the Per pages keep the father picture.
        return p is "per" || p.StartsWith("per/");
    }

    /// <summary>The Per pages always show the father picture (user 2026-10-30: "this picture should be there always (he knew my father)").</summary>
    public static Photo ForPage(string? slug) =>
        (slug ?? "").Trim('/').ToLowerInvariant() is "per" or ['p', 'e', 'r', '/', ..] ? Father : Now;
}
