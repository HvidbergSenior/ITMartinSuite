using System.Globalization;

namespace ITMartinElPriser.Domain;

// ONE answer first (user 2026-12-03: "think about a user with special needs like ADHD"): a big word in colour AND text -
// Billigt nu / Middel pris / Dyrt nu / Vent - and ONE thing to do ("Start opvasken i nat kl. 03:00"). No chart reading needed.
// "Vent" only when waiting saves at least 10 % AND 10 øre on the whole run, else the honest answer is "start nu".

public enum NowLevel { Cheap, Mid, Dear, Wait }

public sealed record NowAnswer(NowLevel Level, string Word, string Action);

public static class NowAdvice
{
    /// <summary>Waiting must save at least this share of the run's cost...</summary>
    public const double WaitShare = 0.10;
    /// <summary>...and at least this many kroner - 3 øre on a kettle is not worth a timer.</summary>
    public const double WaitMinKr = 0.10;

    private static readonly CultureInfo Da = new("da-DK");

    /// <param name="now">The run started now.</param>
    /// <param name="cheapest">The cheapest start among the known prices (may be now).</param>
    /// <param name="rank">Now's price rank in the day, 0 = cheapest, 1 = dearest; null = unknown.</param>
    /// <param name="startVerb">"Start opvasken", "Lad bilen".</param>
    /// <param name="canWait">False for a kettle: it is needed now, so never "Vent".</param>
    /// <param name="nowDk">Danish time now - to say "kl.", "i nat" or "i morgen".</param>
    public static NowAnswer Decide(RunOption now, RunOption? cheapest, double? rank, string startVerb, bool canWait, DateTime nowDk)
    {
        var saved = cheapest is null ? 0 : now.CostKr - cheapest.CostKr;
        if (canWait && cheapest is not null && cheapest.Start > now.Start && saved >= WaitMinKr && saved >= WaitShare * now.CostKr)
            return new(NowLevel.Wait, "Vent", $"{startVerb} {When(cheapest.Start, nowDk)} – så sparer du {Kr(saved)} kr.");

        var level = rank switch { <= 0.33 => NowLevel.Cheap, >= 0.67 => NowLevel.Dear, _ => NowLevel.Mid };
        var word = level switch { NowLevel.Cheap => "Billigt nu", NowLevel.Dear => "Dyrt nu", _ => "Middel pris" };
        var action = !canWait ? $"{startVerb} nu – {Kr(now.CostKr)} kr."
            : saved >= 0.01 ? $"{startVerb} nu – det bliver kun {Kr(saved)} kr billigere senere."
            : $"{startVerb} nu – det bliver ikke billigere.";
        return new(level, word, action);
    }

    /// <summary>"kl. 22:45" today, "i nat kl. 03:00" before 07, "i morgen kl. 13:15".</summary>
    public static string When(DateTime t, DateTime nowDk)
    {
        if (t.Hour < 7 && (t.Date > nowDk.Date || nowDk.Hour < 7)) return $"i nat kl. {t:HH:mm}";
        return t.Date == nowDk.Date ? $"kl. {t:HH:mm}" : $"i morgen kl. {t:HH:mm}";
    }

    private static string Kr(double v) => v.ToString("0.00", Da);
}
