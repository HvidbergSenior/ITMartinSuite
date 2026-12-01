namespace ITMartinHjem.Domain;

// "Få dit nummer" right in Din pakke (user 2026-12-01: "make it visible so maybe a lot of customers will be adding themselves...
// and orders" + "think about simpleness and scaling and only relevant easy access"): name + e-mail + the tick -> a kundenummer and
// logged in, without leaving the shop. Only a NEW e-mail is logged straight in - a known one gets its number by mail, so nobody
// can order as someone else by typing their e-mail.
public static class PackJoinRules
{
    /// <summary>Sign-ups per address (IP) per hour - enough for a family on one line, too few for a bot.</summary>
    public const int MaxPerHour = 5;
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    public const string Note = "Bestilte en pakke på bogshoppen.dk";

    public const string TooMany = "Der er oprettet mange numre herfra lige nu. Prøv igen om en time – eller ring 31 19 47 30.";
    public const string Known = "Du har allerede et nummer – vi har sendt det til din mail igen. Log ind med det herunder.";
    public const string Waiting = "Du er skrevet op. Dit nummer kommer på mail om lidt – log så ind med det herunder.";

    /// <summary>True when this address may sign up once more; the times are the earlier sign-ups from it.</summary>
    public static bool Allowed(IEnumerable<DateTime> earlier, DateTime utcNow) =>
        earlier.Count(t => utcNow - t < Window) < MaxPerHour;

    /// <summary>The page address without the one-off notes (markedfejl, nytnummer), so they do not pile up when sent back to it.</summary>
    public static string WithoutNotes(string pathAndQuery)
    {
        var q = pathAndQuery.IndexOf('?');
        if (q < 0) return pathAndQuery;
        var keep = pathAndQuery[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(x => !x.StartsWith("markedfejl=") && !x.StartsWith("nytnummer=")).ToList();
        return pathAndQuery[..q] + (keep.Count > 0 ? "?" + string.Join("&", keep) : "");
    }

    /// <summary>The mail the customer gets when the pack is held (sent by Kunder to the e-mail behind the number).</summary>
    public static (string Subject, string Body) Confirmation(string code, int reservation, string until, IEnumerable<string> lines, int kr, string? room = null) =>
        ($"Jeg har lagt dine ting til side til {until}",
         $"Hej\n\nTak! Jeg har lagt dine ting fra bogshoppen.dk til side og holder dem til dig til {until} (nr. {reservation}).\n\n"
         + string.Join("\n", lines) + $"\n\nI alt {kr} kr.\n\n"
         + (room is { Length: > 0 }
             ? $"Bunken og vores snak er her – der kan du tage ting ud, og jeg skriver, hvor og hvornår vi mødes:\n{room}\n\n"
             : "Jeg skriver til dig om, hvor og hvornår vi mødes: hos mig, på et loppemarked eller et mødested.\n\n")
         + "Du betaler kontant, når vi mødes – eller med bankoverførsel. Det binder dig ikke.\n\n"
         + $"Dit kundenummer er {SignUpRules.Show(code)}. Gem det – du logger ind med det på bogshoppen.dk.\n\n"
         + "Venlig hilsen\nMartin Hvidberg\nBogshoppen · ITMartin");
}
