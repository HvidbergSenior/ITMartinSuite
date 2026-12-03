using ITMartinElPriser.Domain;

namespace ITMartinMitEl.Domain;

/// <summary>How a household finds out what one device really uses (user 2026-12-01: "all measurable devices").</summary>
public enum MeasureMethod
{
    /// <summary>A photo of the rating plate / energy label - the AI reads model and kWh.</summary>
    LabelPhoto,
    /// <summary>A plug-in meter (stikkontakt-måler, ca. 100 kr) for a day.</summary>
    PlugMeter,
    /// <summary>Switch it off for a day and see how much the house meter drops (on Dag).</summary>
    OffAndWatch,
    /// <summary>The house meter sees it by itself (big, clear blocks - an elbil charging).</summary>
    MeterSees,
}

public sealed record SetupGroup(string Id, string Title, string Why);

/// <summary>One line in the setup's device list: a DeviceCatalog entry, its group and how to measure it.</summary>
public sealed record SetupDevice(string CatalogId, string GroupId, MeasureMethod Measure)
{
    public CatalogEntry Entry => DeviceCatalog.Find(CatalogId) ?? throw new InvalidOperationException($"Unknown catalog id {CatalogId}");
}

/// <summary>
/// The first-time setup's step 3 (user 2026-12-01, list confirmed "list ok"): every device worth measuring, grouped
/// Kan flyttes / Altid tændt / Store forbrugere / Småting, each with ONE way to measure it. Ticked devices go into the
/// household with the catalogue's typical numbers; a photo later replaces them with the real model.
/// </summary>
public static class SetupDevices
{
    public static readonly IReadOnlyList<SetupGroup> Groups =
    [
        new("flyt", "Kan flyttes", "Kan startes når strømmen er billig – her er pengene."),
        new("altid", "Altid tændt", "Kører døgnet rundt – et gammelt skab kan koste flere hundrede kr om året."),
        new("store", "Store forbrugere", "Varme og varmt vand – ofte den største del af regningen."),
        new("smaa", "Småting", "Hver for sig lidt, men de løber op."),
    ];

    public static readonly IReadOnlyList<SetupDevice> All =
    [
        new("vaskemaskine", "flyt", MeasureMethod.LabelPhoto),
        new("opvaskemaskine", "flyt", MeasureMethod.LabelPhoto),
        new("toerretumbler", "flyt", MeasureMethod.LabelPhoto),
        new("toerretumbler-vp", "flyt", MeasureMethod.LabelPhoto),   // half a condenser's kWh (user's ASKO, 2026-12-03)
        new("ovn", "flyt", MeasureMethod.LabelPhoto),
        new("elbil", "flyt", MeasureMethod.MeterSees),

        new("koeleskab", "altid", MeasureMethod.LabelPhoto),
        new("koelefryseskab", "altid", MeasureMethod.LabelPhoto),
        new("fryser", "altid", MeasureMethod.LabelPhoto),
        new("ekstra-koeleskab", "altid", MeasureMethod.PlugMeter),
        new("router", "altid", MeasureMethod.PlugMeter),
        new("nas", "altid", MeasureMethod.PlugMeter),
        new("standby", "altid", MeasureMethod.OffAndWatch),

        new("varmepumpe-vand", "store", MeasureMethod.OffAndWatch),
        new("varmepumpe-luft-luft", "store", MeasureMethod.OffAndWatch),
        new("varmtvandsbeholder", "store", MeasureMethod.OffAndWatch),
        new("elradiator", "store", MeasureMethod.OffAndWatch),
        new("spa", "store", MeasureMethod.OffAndWatch),

        new("tv", "smaa", MeasureMethod.PlugMeter),
        new("computer", "smaa", MeasureMethod.PlugMeter),
        new("gaming-pc", "smaa", MeasureMethod.PlugMeter),
        new("skaerm", "smaa", MeasureMethod.PlugMeter),
        new("kogeplade", "smaa", MeasureMethod.LabelPhoto),
        new("elkedel", "smaa", MeasureMethod.LabelPhoto),
        new("airfryer", "smaa", MeasureMethod.LabelPhoto),
        new("mikroovn", "smaa", MeasureMethod.LabelPhoto),
        new("kaffemaskine", "smaa", MeasureMethod.PlugMeter),   // an espresso boiler kept hot all day shows only on a plug meter
    ];

    public static IEnumerable<SetupDevice> In(string groupId) => All.Where(d => d.GroupId == groupId);

    public static SetupDevice? Find(string catalogId) => All.FirstOrDefault(d => d.CatalogId == catalogId);

    public static string HowToMeasure(MeasureMethod m) => m switch
    {
        MeasureMethod.LabelPhoto => "Tag et billede af mærkepladen (inden i lågen eller bagpå)",
        MeasureMethod.PlugMeter => "Sæt en stikkontakt-måler (ca. 100 kr) på et døgn",
        MeasureMethod.OffAndWatch => "Sluk den et døgn og se hvor meget måleren falder under Dag",
        MeasureMethod.MeterSees => "Elmåleren ser hver opladning af sig selv",
        _ => "",
    };

    /// <summary>
    /// Is this catalog device already in the household? Machines are matched by name start (the household may have
    /// renamed or photographed it: "Opvaskemaskine Bosch ..."), devices by catalog id.
    /// </summary>
    public static bool Has(HouseholdData d, string catalogId)
    {
        var e = DeviceCatalog.Find(catalogId);
        if (e is null) return false;
        if (e.IsRun) return d.Appliances.Any(a => SameMachine(a.Name, e.Name));
        return d.Devices.Any(x => x.CatalogId == catalogId);
    }

    /// <summary>Adds the catalog device with its typical numbers, unless the household has it already.</summary>
    public static bool Add(HouseholdData d, string catalogId)
    {
        if (Has(d, catalogId) || DeviceCatalog.Find(catalogId) is not { } e) return false;
        if (e.IsRun) d.Appliances.Add(e.ToAppliance(d.Appliances.Count == 0 ? 0 : d.Appliances.Max(a => a.SortOrder) + 1));
        else d.Devices.Add(e.ToDevice(d.Devices.Count == 0 ? 0 : d.Devices.Max(x => x.SortOrder) + 1));
        return true;
    }

    /// <summary>Takes out a device added from the catalogue - never one with a photo (that is the user's real machine).</summary>
    public static bool Remove(HouseholdData d, string catalogId)
    {
        if (DeviceCatalog.Find(catalogId) is not { } e) return false;
        return e.IsRun
            ? d.Appliances.RemoveAll(a => SameMachine(a.Name, e.Name) && a.Photo is null && a.Model.Length == 0) > 0
            : d.Devices.RemoveAll(x => x.CatalogId == catalogId && x.Photo is null && x.Model.Length == 0) > 0;
    }

    /// <summary>
    /// A photographed machine/device takes the place of the typical one with the same first word ("Opvaskemaskine" from
    /// the catalogue -> "Opvaskemaskine Bosch SMS4..."), keeping its place in the list; otherwise it is added.
    /// Returns the name it was saved under.
    /// </summary>
    public static string PutPhotographed(HouseholdData d, Appliance? machine, Device? device)
    {
        if (machine is not null)
        {
            var i = d.Appliances.FindIndex(a => a.Photo is null && a.Model.Length == 0 && FirstWord(a.Name) == FirstWord(machine.Name));
            if (i >= 0) { machine.SortOrder = d.Appliances[i].SortOrder; d.Appliances[i] = machine; }
            else { machine.SortOrder = d.Appliances.Count == 0 ? 0 : d.Appliances.Max(a => a.SortOrder) + 1; d.Appliances.Add(machine); }
            return machine.Name;
        }
        if (device is not null)
        {
            var i = d.Devices.FindIndex(x => x.Photo is null && x.Model.Length == 0 && FirstWord(x.Name) == FirstWord(device.Name));
            if (i >= 0) { device.SortOrder = d.Devices[i].SortOrder; device.CatalogId = d.Devices[i].CatalogId; d.Devices[i] = device; }
            else { device.SortOrder = d.Devices.Count == 0 ? 0 : d.Devices.Max(x => x.SortOrder) + 1; d.Devices.Add(device); }
            return device.Name;
        }
        return "";
    }

    private static string FirstWord(string name) => name.Split(' ', '(', '/', '-')[0].Trim().ToLowerInvariant();

    // The first word decides ("Opvaskemaskine" = "Opvaskemaskine Bosch SMS4..." after a photo; a tumbler is a tumbler -
    // the photo tells kondens or varmepumpe).
    private static bool SameMachine(string have, string catalogName) =>
        have.StartsWith(catalogName.Split(' ', '(')[0], StringComparison.OrdinalIgnoreCase);
}
