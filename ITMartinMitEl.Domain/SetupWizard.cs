namespace ITMartinMitEl.Domain;

/// <summary>
/// The first-time setup (user 2026-12-01): Opret -> 1 Elmåler ("Det har vi fundet") -> 2 Apparater (list + photos) ->
/// 3 "Det tyder jeres måler på" -> 4 "Betaler I for meget?" -> Nu. Every step can be skipped, the step is saved so the
/// setup resumes where it was left, it is shown once, and it can be run again from Indstillinger.
/// </summary>
public static class SetupWizard
{
    public const int Steps = 4;

    /// <summary>Hard cap on photos in ONE AI call, and on such calls per household in the setup (CLAUDE.md cost rule).</summary>
    public const int PhotosPerRead = 6;
    public const int MaxReadsPerHousehold = 3;

    public static string Title(int step) => step switch
    {
        1 => "Forbind jeres elmåler",
        2 => "Jeres apparater",
        3 => "Det tyder jeres måler på",
        4 => "Betaler I for meget?",
        _ => "",
    };

    public static int Clamp(int step) => Math.Clamp(step, 1, Steps);

    /// <summary>Next step; past the last one the setup is done.</summary>
    public static void Next(HouseholdData d)
    {
        if (d.SetupStep >= Steps) { d.SetupDone = true; d.SetupStep = Steps; }
        else d.SetupStep = Clamp(d.SetupStep + 1);
    }

    public static void Back(HouseholdData d) => d.SetupStep = Clamp(d.SetupStep - 1);

    /// <summary>"Kom i gang igen" from Indstillinger: from the start, earlier answers kept.</summary>
    public static void Restart(HouseholdData d) { d.SetupDone = false; d.SetupStep = 1; }

    /// <summary>A new account starts the setup (called right after Opret).</summary>
    public static void Begin(HouseholdData d) { d.SetupDone = false; d.SetupStep = 1; }

    public static bool CanReadPhotos(HouseholdData d) => d.SetupPhotoReads < MaxReadsPerHousehold;

    /// <summary>A "Ja" adds the device (typical numbers until a photo); a "Nej" is remembered so it is not asked again.</summary>
    public static void Answer(HouseholdData d, MeterFinding f, bool yes)
    {
        d.MeterAnswers[f.Kind] = yes;
        if (yes && f.CatalogId.Length > 0) SetupDevices.Add(d, f.CatalogId);
    }
}
