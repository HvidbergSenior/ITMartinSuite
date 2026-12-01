using ITMartinElPriser.Domain;

namespace ITMartinMitEl.Domain;

// One phone that asked for notifications. Each device subscribes on its own
// and picks what it wants to hear about.
public sealed class PushSubscriber
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    public bool NotifyCheapest { get; set; } = true;
    public bool NotifyExpensive { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastSentAt { get; set; }
    public int Failures { get; set; }
}

public sealed class HouseholdData
{
    public List<RunEntry> Runs { get; set; } = [];
    public HouseholdSettings Settings { get; set; } = new();
    public List<Appliance> Appliances { get; set; } = Appliance.Defaults();
    public List<Device> Devices { get; set; } = [];
    public List<PushSubscriber> Subscribers { get; set; } = [];
    // "<subscriberId>|<kind>|<yyyy-MM-dd HH:mm>" of pushes already sent, so a
    // restart never double-sends and a day is only announced once.
    public List<string> SentPushes { get; set; } = [];
    // Real bills the household uploaded (newest first) - the foundation for supplier, grid and prices.
    public List<ElBill> Bills { get; set; } = [];
    // "Det har vi fundet om jer" after connecting the meter - true once the user has seen it.
    // Default true so households that were set up before the onboarding existed never see it.
    public bool OnboardingSeen { get; set; } = true;
    // The advisor's visit (2026-11-24): hand-ticked checklist steps (step id -> when) and the note that goes on the
    // handover sheet under "Det aftalte vi". See CustomerSetup.
    public Dictionary<string, DateTime> SetupTicks { get; set; } = [];
    public string AdvisorNotes { get; set; } = "";
    // First-time setup (2026-12-01 prod plan, see SetupWizard): which step the household is on, and whether it is done.
    // Default true so households from before the wizard never get it pushed at them; /opret sets it false.
    public bool SetupDone { get; set; } = true;
    public int SetupStep { get; set; } = 1;
    // "Det tyder jeres måler på" answers: finding kind -> Ja (true) / Nej (false). Asked once.
    public Dictionary<string, bool> MeterAnswers { get; set; } = [];
    // Photo reads used in the setup (each read = ONE AI call with up to SetupWizard.PhotosPerRead photos).
    public int SetupPhotoReads { get; set; }
}
