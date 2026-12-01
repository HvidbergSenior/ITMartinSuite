using FluentAssertions;
using ITMartinElPriser.Domain;
using ITMartinMitEl.Domain;

namespace ITMartinMitEl.Tests;

public class SetupDevicesTests
{
    [Test]
    public void Every_device_in_the_list_exists_in_the_catalogue_and_every_group_has_some()
    {
        SetupDevices.All.Should().OnlyContain(d => DeviceCatalog.Find(d.CatalogId) != null);
        SetupDevices.Groups.Should().OnlyContain(g => SetupDevices.In(g.Id).Any());
        SetupDevices.Groups.Select(g => g.Title).Should().Equal("Kan flyttes", "Altid tændt", "Store forbrugere", "Småting");
    }

    [Test]
    public void Ticking_adds_once_with_typical_numbers_and_unticking_takes_it_out()
    {
        var d = new HouseholdData { Appliances = [], Devices = [] };
        SetupDevices.Add(d, "fryser").Should().BeTrue();
        SetupDevices.Add(d, "fryser").Should().BeFalse("already there");
        d.Devices.Single().Watts.Should().Be(25);
        SetupDevices.Add(d, "ovn").Should().BeTrue();
        d.Appliances.Single().Name.Should().StartWith("Ovn");

        SetupDevices.Remove(d, "fryser").Should().BeTrue();
        d.Devices.Should().BeEmpty();
    }

    [Test]
    public void A_photographed_machine_counts_as_had_and_is_never_unticked_away()
    {
        var d = new HouseholdData { Appliances = [new Appliance { Name = "Opvaskemaskine Bosch", Model = "SMS4HVI33E" }], Devices = [] };
        SetupDevices.Has(d, "opvaskemaskine").Should().BeTrue();
        SetupDevices.Remove(d, "opvaskemaskine").Should().BeFalse();
        d.Appliances.Should().HaveCount(1);
    }
}

public class SetupWizardTests
{
    [Test]
    public void The_steps_run_1_to_4_then_done_and_can_be_restarted()
    {
        var d = new HouseholdData();
        d.SetupDone.Should().BeTrue("households from before the wizard are never pushed into it");
        SetupWizard.Begin(d);
        d.SetupDone.Should().BeFalse();
        for (var i = 1; i < 4; i++) SetupWizard.Next(d);
        d.SetupStep.Should().Be(4);
        SetupWizard.Next(d);
        d.SetupDone.Should().BeTrue();
        SetupWizard.Restart(d);
        (d.SetupDone, d.SetupStep).Should().Be((false, 1));
    }

    [Test]
    public void Photo_reads_are_capped_per_household()
    {
        var d = new HouseholdData { SetupPhotoReads = SetupWizard.MaxReadsPerHousehold };
        SetupWizard.CanReadPhotos(d).Should().BeFalse();
    }
}

public class MeterDetectiveTests
{
    private static readonly DateOnly Start = new(2026, 11, 1);

    /// <summary>14 days: 0,3 kWh base every hour, plus whatever <paramref name="extra"/> adds.</summary>
    private static Dictionary<DateTime, double> Hours(Func<DateTime, double> extra, int days = 14, DateOnly? from = null)
    {
        var h = new Dictionary<DateTime, double>();
        var first = (from ?? Start).ToDateTime(TimeOnly.MinValue);
        for (var t = first; t < first.AddDays(days); t = t.AddHours(1)) h[t] = 0.3 + extra(t);
        return h;
    }

    private static HouseholdData Empty() => new() { Appliances = [], Devices = [] };

    [Test]
    public void Too_little_data_says_nothing()
    {
        MeterDetective.Find(Hours(_ => 0, days: 3), Empty()).Should().BeEmpty();
    }

    [Test]
    public void The_base_load_is_the_quiet_night()
    {
        var f = MeterDetective.Find(Hours(t => t.Hour is >= 17 and <= 21 ? 1.0 : 0), Empty()).Single();
        f.Kind.Should().Be("grundforbrug");
        f.Question.Should().Contain("300 W");
        f.KwhPerYear.Should().Be(2628);
    }

    [Test]
    public void Charging_blocks_look_like_an_elbil_and_are_asked_as_a_question()
    {
        // Every 3rd night 01-04: 11 kW.
        var hours = Hours(t => t.Day % 3 == 0 && t.Hour is >= 1 and <= 3 ? 11 : 0);
        var car = MeterDetective.Find(hours, Empty()).Single(f => f.Kind == "elbil");
        car.AlreadyKnown.Should().BeFalse();
        car.Question.Should().Be("Det ligner en elbil – har I en?");
        car.CatalogId.Should().Be("elbil");
    }

    [Test]
    public void A_known_elbil_is_confirmed_not_asked()
    {
        var d = Empty();
        SetupDevices.Add(d, "elbil");
        var car = MeterDetective.Find(Hours(t => t.Day % 2 == 0 && t.Hour is 2 or 3 ? 9 : 0), d).Single(f => f.Kind == "elbil");
        car.AlreadyKnown.Should().BeTrue();
        car.Question.Should().Be("Det passer med jeres elbil");
    }

    [Test]
    public void A_daily_block_at_the_same_hour_looks_like_a_water_heater()
    {
        var f = MeterDetective.Find(Hours(t => t.Hour == 4 ? 2.0 : 0), Empty()).Single(x => x.Kind == "vandvarmer");
        f.Evidence.Should().Contain("kl. 04");
        f.KwhPerYear.Should().Be(730);
    }

    [Test]
    public void Evening_cooking_is_not_called_a_water_heater()
    {
        // Cooking varies: only every other day.
        MeterDetective.Find(Hours(t => t.Day % 2 == 0 && t.Hour == 18 ? 2.0 : 0), Empty())
            .Should().NotContain(x => x.Kind == "vandvarmer");
    }

    [Test]
    public void Winter_far_above_summer_looks_like_electric_heating()
    {
        var hours = Hours(_ => 0, days: 14, from: new DateOnly(2026, 7, 1));
        foreach (var w in Hours(_ => 0.6, days: 14, from: new DateOnly(2027, 1, 5))) hours[w.Key] = w.Value;
        MeterDetective.Find(hours, Empty()).Should().Contain(x => x.Kind == "elvarme");
    }

    [Test]
    public void A_Ja_adds_the_device_and_a_Nej_is_remembered()
    {
        var d = Empty();
        var car = new MeterFinding("elbil", "elbil", "", "", 0, false);
        SetupWizard.Answer(d, car, yes: true);
        SetupDevices.Has(d, "elbil").Should().BeTrue();
        SetupWizard.Answer(d, new MeterFinding("vandvarmer", "varmtvandsbeholder", "", "", 0, false), yes: false);
        d.MeterAnswers.Should().Contain(new KeyValuePair<string, bool>("vandvarmer", false));
        SetupDevices.Has(d, "varmtvandsbeholder").Should().BeFalse();
    }
}

public class SetupUseCasesTests
{
    private sealed class FakeHouseholds : ITMartinMitEl.Application.IHouseholds
    {
        public readonly HouseholdData D = new() { Appliances = [Appliance.Defaults()[1]], Devices = [] };
        public HouseholdData Data(Guid id) => D;
        public void Update(Guid id, Action<HouseholdData> change) => change(D);
        public DateOnly? ConsumptionUntil(Guid id) => null;
        public IReadOnlyDictionary<DateTime, double> Hours(Guid id, DateOnly from, DateOnly to) => new Dictionary<DateTime, double>();
    }

    private sealed class FakeReader : ITMartinMitEl.Application.IPhotoBatchReader
    {
        public int Calls;
        public int LastCount;
        public Task<IReadOnlyList<ITMartinMitEl.Application.PhotoResult>> IdentifyManyAsync(
            IReadOnlyList<ITMartinMitEl.Application.PhotoInput> photos, CancellationToken ct = default)
        {
            Calls++; LastCount = photos.Count;
            IReadOnlyList<ITMartinMitEl.Application.PhotoResult> r = photos.Select((_, i) => i == 0
                ? new ITMartinMitEl.Application.PhotoResult(i, new Appliance { Name = "Opvaskemaskine Bosch", Model = "SMS4", KwhPerRun = 0.9 }, null, "")
                : new ITMartinMitEl.Application.PhotoResult(i, null, null, "Kunne ikke se et apparat.")).ToList();
            return Task.FromResult(r);
        }
    }

    private static List<ITMartinMitEl.Application.PhotoInput> Photos(int n) =>
        Enumerable.Range(0, n).Select(_ => new ITMartinMitEl.Application.PhotoInput([1], "image/jpeg")).ToList();

    [Test]
    public async Task Many_photos_are_ONE_call_capped_at_six_and_the_photographed_machine_replaces_the_typical_one()
    {
        var h = new FakeHouseholds();
        var reader = new FakeReader();
        var setup = new ITMartinMitEl.Application.SetupUseCases(h, reader);

        var outcome = await setup.ReadPhotosAsync(Guid.Empty, Photos(9));

        reader.Calls.Should().Be(1);
        reader.LastCount.Should().Be(SetupWizard.PhotosPerRead);
        outcome.Problems.Should().Contain(p => p.Contains("de sidste 3"));
        h.D.Appliances.Should().ContainSingle().Which.Model.Should().Be("SMS4");
        outcome.Saved.Should().Equal("Opvaskemaskine Bosch");
    }

    [Test]
    public async Task After_three_reads_no_more_AI_calls()
    {
        var h = new FakeHouseholds();
        var reader = new FakeReader();
        var setup = new ITMartinMitEl.Application.SetupUseCases(h, reader);
        for (var i = 0; i < 5; i++) await setup.ReadPhotosAsync(Guid.Empty, Photos(1));
        reader.Calls.Should().Be(SetupWizard.MaxReadsPerHousehold);
    }
}
