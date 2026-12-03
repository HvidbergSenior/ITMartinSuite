using ITMartinElPriser.Domain;
using ITMartinMitEl.Domain;

namespace ITMartinMitEl.Application;

/// <summary>One answer to "Tag billeder": what was saved, and which photos could not be read.</summary>
public sealed record PhotoReadOutcome(IReadOnlyList<string> Saved, IReadOnlyList<string> Problems, int ReadsLeft);

/// <summary>
/// The first-time setup (SetupWizard): step, ticks, photos, the meter's findings. Each call names the household -
/// the page passes the signed-in one (TenantContext), never one from the url.
/// </summary>
public sealed class SetupUseCases(IHouseholds households, IPhotoBatchReader photos, TimeProvider? clock = null)
{
    private DateOnly Today => DateOnly.FromDateTime((clock ?? TimeProvider.System).GetLocalNow().DateTime);

    public HouseholdData Data(Guid householdId) => households.Data(householdId);

    public void Begin(Guid householdId) => households.Update(householdId, SetupWizard.Begin);
    public void Restart(Guid householdId) => households.Update(householdId, SetupWizard.Restart);
    public void Next(Guid householdId) => households.Update(householdId, SetupWizard.Next);
    public void Back(Guid householdId) => households.Update(householdId, SetupWizard.Back);
    /// <summary>Pre-picks the elaftale from the meter's company when nothing better is known (no bill, nothing chosen).</summary>
    public void GuessSupplier(Guid householdId) => households.Update(householdId, d =>
    {
        if (d.Bills.Count > 0) return;
        if (d.Settings.SupplierId is { Length: > 0 } id && id != SupplierPreset.Typical.Id) return;
        if (SupplierPreset.FromMeterCompany(d.Settings.Meter?.SupplierName) is { } p) d.Settings.SupplierId = p.Id;
    });

    public void Finish(Guid householdId) => households.Update(householdId, d => { d.SetupDone = true; d.SetupStep = SetupWizard.Steps; });

    public bool Has(Guid householdId, string catalogId) => SetupDevices.Has(households.Data(householdId), catalogId);

    public void Tick(Guid householdId, string catalogId, bool on) =>
        households.Update(householdId, d => { if (on) SetupDevices.Add(d, catalogId); else SetupDevices.Remove(d, catalogId); });

    /// <summary>
    /// Up to SetupWizard.PhotosPerRead photos in ONE AI call; at most SetupWizard.MaxReadsPerHousehold such calls per
    /// household. Extra photos are refused with a sentence, not silently dropped.
    /// </summary>
    public async Task<PhotoReadOutcome> ReadPhotosAsync(Guid householdId, IReadOnlyList<PhotoInput> batch, CancellationToken ct = default)
    {
        var data = households.Data(householdId);
        var left = SetupWizard.MaxReadsPerHousehold - data.SetupPhotoReads;
        if (batch.Count == 0) return new([], [], left);
        if (!SetupWizard.CanReadPhotos(data))
            return new([], ["I har brugt billederne i opsætningen. Tag flere billeder under Enheder bagefter."], 0);

        var problems = new List<string>();
        var take = batch.Take(SetupWizard.PhotosPerRead).ToList();
        if (batch.Count > take.Count)
            problems.Add($"Kun {SetupWizard.PhotosPerRead} billeder ad gangen – de sidste {batch.Count - take.Count} kom ikke med.");

        // Counted BEFORE the call, so a failing call also counts (it was paid for).
        households.Update(householdId, d => d.SetupPhotoReads++);
        IReadOnlyList<PhotoResult> results;
        try { results = await photos.IdentifyManyAsync(take, ct); }
        catch (InvalidOperationException ex)
        {
            problems.Add(ex.Message);
            return new([], problems, left - 1);
        }

        var saved = new List<string>();
        households.Update(householdId, d =>
        {
            foreach (var r in results.OrderBy(r => r.Index))
            {
                if (r.Machine is null && r.Device is null) { problems.Add($"Billede {r.Index + 1}: {r.Note}"); continue; }
                saved.Add(SetupDevices.PutPhotographed(d, r.Machine, r.Device));
            }
        });
        return new(saved, problems, left - 1);
    }

    /// <summary>What the meter points at, a year back (winter vs summer needs both). Empty until 7 days are measured.</summary>
    public IReadOnlyList<MeterFinding> Findings(Guid householdId) =>
        MeterDetective.Find(households.Hours(householdId, Today.AddDays(-365), Today.AddDays(1)), households.Data(householdId));

    public void Answer(Guid householdId, MeterFinding finding, bool yes) =>
        households.Update(householdId, d => SetupWizard.Answer(d, finding, yes));

    /// <summary>kWh a year from the meter (last 365 days, scaled when fewer days are measured; 0 under 14 days).</summary>
    public (double KwhPerYear, int Days) YearlyUse(Guid householdId)
    {
        var hours = households.Hours(householdId, Today.AddDays(-365), Today.AddDays(1));
        var days = hours.Keys.Select(DateOnly.FromDateTime).Distinct().Count();
        return (days >= 14 ? Math.Round(hours.Values.Sum() * 365.0 / days / 10) * 10 : 0, days);
    }
}
