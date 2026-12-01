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
    // Word for word the same as itmartin.dk (user 2026-12-01: "begge steder?" - yes); Bogshoppen adds only BogshoppenText2.
    public const string BogshoppenText = ItMartinText;
    public const string BogshoppenText2 =
        "Du er velkommen til at kigge, men læg til side og \"Få dit nummer\" åbner først 1. januar. Glæd dig – der er tusindvis " +
        "af bøger, film, musik og tegneserier klar.";

    public const string ItMartinTitle = "ITMartin åbner igen 1. januar 2027";
    public const string ItMartinText =
        "Jeg spurgte min a-kasse, om der var en vej, så jeg kunne fortsætte i december. Jeg er i december på et iværksætterkursus, " +
        "som a-kassen selv har sat i gang, og 1. januar starter jeg op på fuld tid. Alligevel er reglerne strikse: ingen drift i " +
        "virksomheden, mens jeg får dagpenge. Derfor lukker jeg mit CVR pr. 30. november og åbner det igen 1. januar 2027 – samme " +
        "navn, samme CVR. 100 procent.";
}
