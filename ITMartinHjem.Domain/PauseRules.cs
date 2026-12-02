namespace ITMartinHjem.Domain;

/// <summary>December 2026 pause (user 2026-12-01, a-kassen's answer the same day): ITMartin's CVR is closed per 30.11.2026 so
/// December can be on dagpenge, and NO drift is allowed - not even reservations, pre-orders or getting ready. Both sites say so
/// as a fact, and every way to order, reserve, bid or get a kundenummer is shut until 1.1.2027. Switches off by the date by
/// itself, so nothing has to be remembered on New Year's Day.</summary>
public static class PauseRules
{
    public static readonly DateTime From = new(2026, 12, 1);
    public static readonly DateTime ReopensOn = new(2027, 1, 1);

    public static bool Closed(DateTime day) => day.Date >= From && day.Date < ReopensOn;

    /// <summary>The answer every closed order/reserve/bid/sign-up path gives.</summary>
    public const string Message = "Bogshoppen åbner 1. januar 2027 – indtil da kan du kigge, men ikke lægge til side eller bestille.";

    /// <summary>After the julekalender's offer while closed (user 2026-12-01: "desværre I kunne have haft dette").</summary>
    public const string MissedOffer = "Desværre – det kunne I have haft. Vi åbner 1. januar 2027.";

    public const string BogshoppenTitle = "Bogshoppen åbner 1. januar 2027";
    // Own "vi" version (user 2026-12-02: "skriv gerne vi i stedet for jeg på bogshoppen. hilsen bogshoppen").
    public const string BogshoppenText =
        "A-kassen tillader ingen drift, mens der er dagpenge i december – også selvom vi er på kursus i at blive " +
        "selvstændige :-) Derfor holder vi pause og åbner igen " +
        "1. januar 2027 på fuld tid – samme navn, samme CVR.";
    public const string BogshoppenSign = "Hilsen Rico og Martin"; // user 2026-12-02 (was "Hilsen Bogshoppen")
    public const string BogshoppenText2 =
        "Du kan kigge, men læg til side og \"Få dit nummer\" åbner først 1. januar.";

    // Shortened 2026-12-02 (user: "the message about a kasse needs to be shorter").
    public const string ItMartinTitle = "ITMartin åbner igen 1. januar 2027";
    public const string ItMartinText =
        "Min a-kasse tillader ingen drift, mens jeg får dagpenge i december – også selvom jeg er på kursus i at blive " +
        "selvstændig :-) Derfor holder jeg pause og åbner igen " +
        "1. januar 2027 på fuld tid – samme navn, samme CVR.";
}
