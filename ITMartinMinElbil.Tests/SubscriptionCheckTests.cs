using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using ITMartinElPriser.Domain;
using ITMartinMinElbil.Domain;
using ITMartinMinElbil.Infrastructure;

namespace ITMartinMinElbil.Tests;

public class SubscriptionCheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 3);

    private static Needs Street(int km) => new(km, 18.5, 5, false, Parking.IngenFastPlads, 2.0, "egen", 2.38);

    [Test]
    public void Year_kwh_is_km_times_consumption()
    {
        Street(15000).KwhPerYear.Should().BeApproximately(2775, 0.01);
    }

    [Test]
    public void Shares_go_to_lyn_work_and_the_parking_place()
    {
        var p = (Street(12000) with { Parking = Parking.Forening, FastSharePct = 10, WorkSharePct = 20 }).ToProfile();
        p.SharePct[ChargeSpot.Lyn].Should().Be(10);
        p.SharePct[ChargeSpot.Arbejde].Should().Be(20);
        p.SharePct[ChargeSpot.Forening].Should().Be(70);
        p.SharePct[ChargeSpot.Hjem].Should().Be(0);
        p.KwhPerMonth.Should().BeApproximately(12000 * 0.185 / 12, 0.01);
    }

    [Test]
    public void Silly_input_is_clamped()
    {
        var n = new Needs(500_000, 2, 150, false, Parking.Forening, 99, "egen", -3).Clamped();
        n.KmPerYear.Should().Be(Needs.MaxKm);
        n.KwhPer100Km.Should().Be(8);
        n.FastSharePct.Should().Be(100);
        n.WorkSharePct.Should().Be(0);
        n.HomeKrPerKwh.Should().Be(10);
        n.ForeningKrPerKwh.Should().Be(0);
    }

    [Test]
    public void Few_km_on_the_street_no_subscription_is_cheapest()
    {
        var r = SubscriptionCheck.Compare(Street(8000), Today);
        r.Best!.Id.Should().Be(SubscriptionCheck.NoneId);
    }

    [Test]
    public void Many_km_on_the_street_free_charging_wins()
    {
        var r = SubscriptionCheck.Compare(Street(40000), Today);
        r.Best!.Id.Should().Be("clever-one");
        r.SavedVsNone.Should().BeGreaterThan(0);
    }

    [Test]
    public void The_list_is_sorted_by_first_year_and_impossible_ones_last()
    {
        var r = SubscriptionCheck.Compare(Street(15000) with { Parking = Parking.EgenPladsUdenBoks }, Today);
        var ok = r.Options.TakeWhile(o => o.Problem is null).ToList();
        ok.Select(o => o.FirstYear).Should().BeInAscendingOrder();
        r.Options.Skip(ok.Count).Should().OnlyContain(o => o.Problem != null);
        // Without a box only products that bring one can charge at home.
        r.Options.Single(o => o.Id == SubscriptionCheck.NoneId).Problem.Should().NotBeNull();
        r.Best!.GivesBox.Should().BeTrue();
    }

    [Test]
    public void Without_own_parking_boxes_cannot_be_chosen()
    {
        var r = SubscriptionCheck.Compare(Street(15000) with { Parking = Parking.Forening }, Today);
        r.Options.Where(o => o.GivesBox).Should().OnlyContain(o => o.Problem == "kræver din egen p-plads til ladeboksen");
        r.Options.Where(o => !o.GivesBox).Should().OnlyContain(o => o.Problem == null);
    }

    [Test]
    public void Included_kwh_are_said_in_words_not_as_a_monthly_number()
    {
        var r = SubscriptionCheck.Compare(Street(15000), Today);
        var lines = r.Options.Single(o => o.Id == "norlys-ude-15").Lines;
        lines.Should().OnlyContain(l => !l.PaidVia.Contains("kWh inkl."));
        lines.First().PaidVia.Should().EndWith("(inkl. i abonnementet)");
    }

    [Test]
    public void One_off_installation_counts_in_the_first_year()
    {
        var r = SubscriptionCheck.Compare(Street(15000) with { Parking = Parking.EgenPladsUdenBoks }, Today);
        var box = r.Options.Single(o => o.Id == "clever-box");
        box.OneOff.Should().Be(8999);
        box.FirstYear.Should().Be(box.PerYear + 8999);
    }

    [Test]
    public void Bands_cover_the_km_range_without_gaps()
    {
        var r = SubscriptionCheck.Compare(Street(15000), Today);
        r.Bands.Should().NotBeEmpty();
        r.Bands[0].FromKm.Should().Be(2000);
        r.Bands[^1].ToKm.Should().Be(60000);
        for (var i = 1; i < r.Bands.Count; i++) r.Bands[i].FromKm.Should().Be(r.Bands[i - 1].ToKm + 500);
        r.Bands.Select(b => b.Id).Should().Contain(new[] { SubscriptionCheck.NoneId, "clever-one" });
    }

    [Test]
    public void Old_or_unverified_prices_are_flagged()
    {
        SubscriptionCheck.IsOld(new(2026, 11, 26), Today).Should().BeFalse();
        SubscriptionCheck.IsOld(new(2026, 9, 1), Today).Should().BeTrue();
        var r = SubscriptionCheck.Compare(Street(15000) with { Parking = Parking.EgenPladsMedBoks }, Today);
        r.Options.Single(o => o.Id == "ok-hjem").CheckPrice.Should().BeTrue();          // Unverified
        r.Options.Single(o => o.Id == "tesla-sub").CheckPrice.Should().BeTrue();        // checked 29.5.2026
        r.Options.Single(o => o.Id == "clever-one-box").CheckPrice.Should().BeFalse();  // checked 26.11.2026
    }

    [Test]
    public void Owners_with_a_box_are_told_when_a_product_brings_another()
    {
        var r = SubscriptionCheck.Compare(Street(15000) with { Parking = Parking.EgenPladsMedBoks }, Today);
        r.Options.Single(o => o.Id == "clever-you").Note.Should().StartWith("Du har allerede en ladeboks");
    }

    [Test]
    public void Night_price_is_the_average_of_kl_0_to_6_of_the_newest_full_day()
    {
        var hours = Enumerable.Range(0, 24).Select(h => new { start = $"2026-12-04T{h:00}:00:00", krPerKwh = h < 6 ? 2.0 + h * 0.1 : 6.0 });
        var json = JsonSerializer.Serialize(new { today = new { hours = Array.Empty<object>() }, tomorrow = new { hours } });
        var p = ElPriserNightPrice.Parse(JsonDocument.Parse(json).RootElement, "DK1");
        p!.KrPerKwh.Should().BeApproximately(2.25, 0.001);
        p.Date.Should().Be(new DateOnly(2026, 12, 4));
    }

    [Test]
    public void Night_price_is_null_when_the_night_is_missing()
    {
        var json = """{"today":{"hours":[{"start":"2026-12-03T14:00:00","krPerKwh":6.0}]},"tomorrow":null}""";
        ElPriserNightPrice.Parse(JsonDocument.Parse(json).RootElement, "DK1").Should().BeNull();
    }

    [Test]
    public void Layers_point_inwards()
    {
        Refs(typeof(SubscriptionCheck).Assembly).Should().NotContain(n => n.StartsWith("ITMartinMinElbil.Application") || n.StartsWith("ITMartinMinElbil.Infrastructure") || n.StartsWith("Microsoft.AspNetCore"));
        Refs(typeof(ITMartinMinElbil.Application.Subscriptions).Assembly).Should().NotContain(n => n.StartsWith("ITMartinMinElbil.Infrastructure") || n.StartsWith("Microsoft.AspNetCore"));
    }

    private static IEnumerable<string> Refs(Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name ?? "");
}
