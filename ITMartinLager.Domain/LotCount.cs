namespace ITMartinLager.Domain;

// Optælling (user 2026-11-28, Marianne's piles: "Basserne and Anders And blade only need to find interesting ones. use the cover...
// if not interesting ok with 25 - 100 kr... CDs right now ... ok with 10 for 100", "Tegneserier also look at covers and also Books").
// A box with this Kind is read differently: only the interesting blade, albums and books one by one (from their covers); the rest
// counted as ONE lot per series/kind ("Always find the interesting ones" - also CDs) ("Blandede Anders And-blade", quantity = how many) - sold in the 100 kr packs. CDs: one lot.
// Film/DVD, VHS and Jumbobøger are skipped - they were read one by one already.
public static class LotCount
{
    public const string Kind = "Optælling";

    public const string Hint = "OPTÆLLING - ikke en almindelig registrering. "
        + "Spring film/DVD'er/Blu-ray, VHS og Jumbobøger helt over - de er allerede registreret. "
        + "Anders And-blade, Basserne og andre serieblade, tegneserie-album og bøger: se på hvert omslag, og registrér KUN de interessante "
        + "enkeltvis med serie, nummer og år, som de står på omslaget (fx fra før 1975, nr. 1, jubilæums-, jule- og særnumre, førsteudgaver, "
        + "sjældne serier og kendte tegnere). Alle de andre: tæl dem, og skriv ÉN vare pr. serie eller slags med title »Blandede <serie>« "
        + "(fx »Blandede Anders And-blade«, »Blandede tegneserie-album«, »Blandede bøger«), kind som de er, quantity = antal, confidence 1. "
        + "CD'er og kassettebånd: registrér også her de interessante enkeltvis (samlerobjekter, bokssæt, forseglede, sjældne udgaver, "
        + "kendte samler-kunstnere). Tæl alle de andre, og skriv ÉN vare med title »Blandede CD'er – se billedet«, kind CD, quantity = antal, confidence 1. "
        + "Find ALTID de interessante - på alle slags. "
        + "Tæl række for række på hele billedet, så antallet passer.";

    /// <summary>The reader's hint for a box: Optælling's own, else the capture button's.</summary>
    public static string HintFor(string? boxKind) => boxKind == Kind ? Hint : ITMartinVarer.Contracts.CaptureKinds.HintFor(boxKind);

    /// <summary>A counted lot ("Blandede ..."): its counts from different photos ADD UP - each photo shows other copies
    /// (2026-11-28: 656 CDs counted over 10 photos were saved as 96, the most in one photo).</summary>
    public static bool IsLot(string title) => title.StartsWith("Blandede ", StringComparison.OrdinalIgnoreCase);

    public static bool IsHint(string hint) => hint.StartsWith("OPTÆLLING", StringComparison.Ordinal);
}
