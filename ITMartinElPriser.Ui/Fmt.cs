using System.Globalization;
using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Ui;

/// <summary>Numbers and words the way both front pages write them.</summary>
public static class Fmt
{
    public static readonly CultureInfo Da = new("da-DK");

    public static string Kr(double? v) => v is { } x ? x.ToString("0.00", Da) : "–";
    public static string Kwh(double v) => v.ToString("0.##", Da);

    /// <summary>"2 timer", "3 t 45 min", "45 min".</summary>
    public static string Hours(double h)
    {
        var whole = (int)h;
        var min = (int)Math.Round((h - whole) * 60);
        if (min == 0) return whole == 1 ? "1 time" : $"{whole} timer";
        return whole == 0 ? $"{min} min" : $"{whole} t {min} min";
    }

    public static string Band(double rank) => rank <= 0.33 ? "band-cheap" : rank >= 0.67 ? "band-expensive" : "band-mid";

    public static string Level(double? rank) => rank switch
    {
        null => "lvl-mid",
        <= 0.33 => "lvl-cheap",
        >= 0.67 => "lvl-expensive",
        _ => "lvl-mid",
    };

    /// <summary>Colour AND word: "Vent" in the middle colour - the word says it.</summary>
    public static string AnswerClass(NowLevel l) => l switch
    {
        NowLevel.Cheap => "lvl-cheap",
        NowLevel.Dear => "lvl-expensive",
        _ => "lvl-mid",
    };

    /// <summary>"du/dit" in the free app, "I/jeres" in MinElpris (one household).</summary>
    public static string You(bool household) => household ? "I" : "du";
    public static string Your(bool household) => household ? "jeres" : "dit";
}
