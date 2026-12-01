using FluentAssertions;
using ITMartinElPriser.Domain;
using ITMartinMitEl.Domain;
using ITMartinMitEl.Application;
using ITMartinMitEl.Infrastructure;

namespace ITMartinElPriser.Tests;

[TestFixture]
public class PriceModelTests
{
    // A synthetic day: 15-minute slots, spot price by hour so cheap hours
    // are 02-04 and dear hours are 17-19. Tomorrow (if included) is flat.
    private static List<PricePoint> Day(DateOnly date, Func<int, double> spotByHour)
    {
        var list = new List<PricePoint>();
        for (var h = 0; h < 24; h++)
            for (var q = 0; q < 4; q++)
            {
                var t = date.ToDateTime(new TimeOnly(h, q * 15));
                list.Add(new PricePoint { TimeDk = t, TimeUtc = t.AddHours(-2), PriceKrPerKwh = spotByHour(h) });
            }
        return list;
    }

    private static double Shape(int h) => h switch { >= 2 and < 4 => 0.20, >= 17 and < 19 => 2.00, _ => 1.00 };

    private static HouseholdData Household(bool allIn = false) => new()
    {
        Settings = new HouseholdSettings { ShowAllIn = allIn, QuietFromHour = 23, QuietToHour = 6 },
        Appliances = [new Appliance { Name = "Vaskemaskine", KwhPerRun = 1.0, DurationHours = 2, SortOrder = 0 }],
    };

    private static readonly DateOnly Today = new(2026, 9, 14);

    [Test]
    public void Day_has_96_quarters_with_the_current_one_marked()
    {
        // Quarter 17:30 costs 3.00, the rest of 17-19 costs 2.00 - only the quarter view can show it.
        var raw = Day(Today, Shape);
        raw.Single(p => p.TimeDk == Today.ToDateTime(new TimeOnly(17, 30))).PriceKrPerKwh = 3.00;

        var snap = PriceModel.Build(raw, Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(17, 40)));

        var q = snap.Today!.Quarters;
        q.Should().HaveCount(96);
        q.Single(x => x.IsNow).Start.Should().Be(Today.ToDateTime(new TimeOnly(17, 30)));
        q.Single(x => x.IsNow).KrPerKwh.Should().Be(3.00);
        q.Single(x => x.IsNow).Rank01.Should().Be(1);                  // dearest quarter of the day
        q.Count(x => x.IsPast).Should().Be(17 * 4 + 2);                // 00:00-17:30 are past
        snap.Today.Hours.Single(h => h.IsNow).KrPerKwh.Should().Be(2.25);   // the hour averages it away
    }

    [Test]
    public void Cheapest_before_night_is_done_by_23()
    {
        // 21-23 costs 0.50, 22-24 would be cheaper (0.10 from 23) but runs into the night.
        var raw = Day(Today, h => h switch { 21 or 22 => 0.50, 23 => 0.10, _ => 1.00 });
        var s = new HouseholdSettings { ShowAllIn = false, QuietFromHour = 23, QuietToHour = 6 };
        var wash = new Appliance { Name = "Opvask", KwhPerRun = 1.0, DurationHours = 2 };

        var eve = PriceModel.CheapestBeforeNight(raw, s, wash, Today.ToDateTime(new TimeOnly(15, 5)));

        eve!.Start.Should().Be(Today.ToDateTime(new TimeOnly(21, 0)));
        eve.End.Should().Be(Today.ToDateTime(new TimeOnly(23, 0)));
        PriceModel.CheapestBeforeNight(raw, s, wash, Today.ToDateTime(new TimeOnly(23, 10))).Should().BeNull();   // night already
        PriceModel.CheapestBeforeNight(raw, s, wash, Today.ToDateTime(new TimeOnly(21, 30))).Should().BeNull();   // no 2 h left
    }

    [Test]
    public void Cheapest_at_night_starts_in_the_quiet_hours()
    {
        // Two days: tomorrow 02-04 is cheapest (0.20, Shape); today 21-23 is cheap too (0.50) but not night.
        var raw = Day(Today, h => h is 21 or 22 ? 0.50 : 1.00).Concat(Day(Today.AddDays(1), Shape)).ToList();
        var s = new HouseholdSettings { ShowAllIn = false, QuietFromHour = 23, QuietToHour = 6 };
        var wash = new Appliance { Name = "Opvask", KwhPerRun = 1.0, DurationHours = 2 };

        var night = PriceModel.CheapestAtNight(raw, s, wash, Today.ToDateTime(new TimeOnly(15, 0)));

        night!.Start.Should().Be(Today.AddDays(1).ToDateTime(new TimeOnly(2, 0)));
        night.CostKr.Should().Be(0.20);
        PriceModel.CheapestAtNight(Day(Today, Shape), s, wash, Today.ToDateTime(new TimeOnly(15, 0)))
            .Should().BeNull();   // tomorrow's prices not out: every night run passes midnight, so none is known
    }

    [Test]
    public void Hourly_data_still_gives_four_quarters_per_hour()
    {
        var raw = Day(Today, Shape).Where(p => p.TimeDk.Minute == 0).ToList();   // 24 hourly points

        var snap = PriceModel.Build(raw, Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(9, 0)));

        snap.Today!.Quarters.Should().HaveCount(96);
        snap.Today.Quarters.Where(x => x.Start.Hour == 2).Should().OnlyContain(x => x.KrPerKwh == 0.20);
    }

    [Test]
    public void Now_price_is_the_current_quarter_and_ranked_against_the_day()
    {
        var snap = PriceModel.Build(Day(Today, Shape), Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(17, 40)));

        snap.HasData.Should().BeTrue();
        snap.NowKrPerKwh.Should().Be(2.00);
        snap.NowRank01.Should().Be(1.0, "17:40 is in the dearest hour");
        snap.Today!.Cheapest!.Start.Hour.Should().Be(2);
        snap.Today.Dearest!.Start.Hour.Should().Be(17);
    }

    [Test]
    public void Run_cost_is_summed_over_every_slot_the_machine_is_on_not_the_start_price()
    {
        // Start 16:00: first hour at 1.00, second hour at 2.00 -> 1 kWh spread
        // evenly = 0.5 kWh * 1.00 + 0.5 kWh * 2.00 = 1.50 kr, NOT 1.00 kr.
        var snap = PriceModel.Build(Day(Today, Shape), Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(16, 0)));

        var wash = snap.Appliances.Single();
        wash.Now!.Start.Should().Be(Today.ToDateTime(new TimeOnly(16, 0)));
        wash.Now.CostKr.Should().Be(1.50);
    }

    [Test]
    public void Cheapest_run_today_ignores_quiet_hours_and_the_past()
    {
        // Cheap hours are 02-04 but that's night (quiet) and already past at
        // 10:00 - the best daytime start is any 2 h block at 1.00 = 1.00 kr.
        var snap = PriceModel.Build(Day(Today, Shape), Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(10, 0)));

        var wash = snap.Appliances.Single();
        wash.CheapestToday!.CostKr.Should().Be(1.00);
        wash.CheapestToday.Start.Hour.Should().BeGreaterThanOrEqualTo(6);
        wash.DearestUpcoming!.Start.Should().Be(Today.ToDateTime(new TimeOnly(17, 0)));
        wash.DearestUpcoming.CostKr.Should().Be(2.00);
    }

    [Test]
    public void A_run_never_bridges_a_gap_where_tomorrow_is_not_published_yet()
    {
        // At 23:00 with only today's data, a 2 h run starting 23:00 would need
        // slots into tomorrow that don't exist - so there is no "Now" option.
        var snap = PriceModel.Build(Day(Today, Shape), Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(23, 0)));

        snap.Appliances.Single().Now.Should().BeNull();
        snap.Tomorrow.Should().BeNull();
    }

    [Test]
    public void Tomorrow_appears_once_published_and_gets_its_own_cheapest()
    {
        var points = Day(Today, Shape).Concat(Day(Today.AddDays(1), _ => 0.50)).ToList();
        var snap = PriceModel.Build(points, Household().Settings, Household().Appliances, Today.ToDateTime(new TimeOnly(14, 0)));

        snap.Tomorrow.Should().NotBeNull();
        snap.Tomorrow!.Hours.Should().HaveCount(24);
        snap.Appliances.Single().CheapestTomorrow!.CostKr.Should().Be(0.50);
    }

    [Test]
    public void All_in_price_is_higher_than_spot_and_includes_vat()
    {
        var spot = PriceModel.Build(Day(Today, _ => 1.00), Household(allIn: false).Settings, Household(allIn: false).Appliances, Today.ToDateTime(new TimeOnly(10, 0)));
        var allIn = PriceModel.Build(Day(Today, _ => 1.00), Household(allIn: true).Settings, Household(allIn: true).Appliances, Today.ToDateTime(new TimeOnly(10, 0)));

        spot.NowKrPerKwh.Should().Be(1.00);
        allIn.NowKrPerKwh.Should().BeGreaterThan(1.25, "spot + nettarif + afgift + tillæg, times 1.25 moms");
    }

    [Test]
    public void No_data_means_no_made_up_numbers()
    {
        var snap = PriceModel.Build([], Household().Settings, Household().Appliances, DateTime.Now);

        snap.HasData.Should().BeFalse();
        snap.NowKrPerKwh.Should().BeNull();
        snap.Appliances.Should().BeEmpty();
    }

    [TestCase(23, 6, 23, true)]
    [TestCase(23, 6, 3, true)]
    [TestCase(23, 6, 6, false)]
    [TestCase(23, 6, 12, false)]
    [TestCase(1, 5, 3, true)]
    [TestCase(1, 5, 0, false)]
    [TestCase(7, 7, 7, false)]
    public void Quiet_hours_wrap_around_midnight(int from, int to, int hour, bool quiet)
    {
        var s = new HouseholdSettings { QuietFromHour = from, QuietToHour = to };
        PriceModel.IsQuiet(Today.ToDateTime(new TimeOnly(hour, 0)), s).Should().Be(quiet);
    }
}

[TestFixture]
public class BillReconciliationTests
{
    // Straight off the household's NRGi "Min aftale" page, Sept 2026, all
    // inkl. moms: tillæg 9, transmission 5.38, system 9, elafgift 1,
    // nettarif (N1, summer) 13.43 = 37.81 øre on top of spot x 1.25.
    [Test]
    public void All_in_price_matches_the_real_nrgi_n1_bill_lines()
    {
        var settings = new HouseholdSettings { SupplierId = "nrgi-time", GridCompanyId = "n1" };
        var summerDay = new PricePoint { TimeDk = new DateTime(2026, 9, 14, 12, 0, 0), PriceKrPerKwh = 1.0000 };

        var priced = PriceBreakdownCalculator.Compute(summerDay, settings);

        var nonSpotInklMoms = (priced.TotalKrPerKwh - 1.0 * 1.25) * 100;
        nonSpotInklMoms.Should().BeApproximately(37.81, 0.05);
        priced.TotalKrPerKwh.Should().BeApproximately(1.6281, 0.001);
    }
}

[TestFixture]
public class RunCostTests
{
    private static List<PricePoint> Day(DateOnly date, Func<int, double> spotByHour)
    {
        var list = new List<PricePoint>();
        for (var h = 0; h < 24; h++)
            for (var q = 0; q < 4; q++)
            {
                var t = date.ToDateTime(new TimeOnly(h, q * 15));
                list.Add(new PricePoint { TimeDk = t, TimeUtc = t.AddHours(-2), PriceKrPerKwh = spotByHour(h) });
            }
        return list;
    }

    private static readonly DateOnly D = new(2026, 9, 14);
    private static readonly HouseholdSettings Spot = new() { ShowAllIn = false };
    private static readonly Appliance Wash = new() { Name = "Vaskemaskine", KwhPerRun = 1.0, DurationHours = 2 };

    [Test]
    public void A_run_split_per_clock_hour_adds_up_to_the_run()
    {
        // 1 kWh over 2 h from 14:30: 14:30-15 (0.25 kWh at 1.00), 15-16 (0.5 at 2.00), 16-16:30 (0.25 at 3.00).
        var raw = Day(D, h => h switch { 14 => 1.00, 15 => 2.00, 16 => 3.00, _ => 1.00 });
        var a = new Appliance { KwhPerRun = 1, DurationHours = 2 };
        var start = D.ToDateTime(new TimeOnly(14, 30));

        var hours = PriceModel.RunHours(raw, Spot, a, start);

        hours.Select(h => h.Start.Hour).Should().Equal(14, 15, 16);
        hours.Select(h => h.Kwh).Should().Equal(0.25, 0.5, 0.25);
        hours.Select(h => h.KrPerKwh).Should().Equal(1.00, 2.00, 3.00);
        hours.Sum(h => h.CostKr).Should().BeApproximately(PriceModel.CostOfRun(raw, Spot, a, start)!.CostKr, 0.02);
    }

    [Test]
    public void A_registered_run_is_priced_over_its_whole_duration_from_a_snapped_start()
    {
        // 16:00-17:00 at 1.00, 17:00-19:00 at 2.00. Started 16:07 -> snapped to
        // 16:00; run = 4 slots at 1.00 + 4 slots at 2.00 = 1.50 kr for 1 kWh.
        var raw = Day(D, h => h >= 17 && h < 19 ? 2.00 : 1.00);

        var run = PriceModel.CostOfRun(raw, Spot, Wash, D.ToDateTime(new TimeOnly(16, 7)));

        run!.Start.Should().Be(D.ToDateTime(new TimeOnly(16, 0)));
        run.CostKr.Should().Be(1.50);
        run.AvgKrPerKwh.Should().Be(1.5);
    }

    [Test]
    public void Day_range_gives_the_best_and_worst_possible_start_that_day()
    {
        var raw = Day(D, h => h >= 17 && h < 19 ? 2.00 : h >= 2 && h < 4 ? 0.20 : 1.00);

        var (cheapest, dearest) = PriceModel.DayRange(raw, Spot, Wash, D);

        cheapest!.Start.Should().Be(D.ToDateTime(new TimeOnly(2, 0)));
        cheapest.CostKr.Should().Be(0.20);
        dearest!.Start.Should().Be(D.ToDateTime(new TimeOnly(17, 0)));
        dearest.CostKr.Should().Be(2.00);
    }

    [Test]
    public void A_run_that_would_cross_into_unpublished_hours_cannot_be_priced()
    {
        var raw = Day(D, _ => 1.00);
        PriceModel.CostOfRun(raw, Spot, Wash, D.ToDateTime(new TimeOnly(23, 0))).Should().BeNull();
    }

    [Test]
    public void Cheapest_from_now_looks_12_hours_ahead_and_skips_the_quiet_hours()
    {
        // From 20:07: tonight 02-04 is cheapest but quiet; tomorrow 07-09 is cheap and within 12 hours;
        // tomorrow 13-15 is cheaper still, but 17 hours away (user 2026-10-21: "within the next half day").
        var raw = Day(D, h => h >= 21 && h < 23 ? 0.80 : 1.00)
            .Concat(Day(D.AddDays(1), h => h >= 2 && h < 4 ? 0.10 : h >= 7 && h < 9 ? 0.50 : h >= 13 && h < 15 ? 0.30 : 1.00)).ToList();
        var quiet = new HouseholdSettings { ShowAllIn = false, QuietFromHour = 23, QuietToHour = 6 };

        var best = PriceModel.CheapestFrom(raw, quiet, Wash, D.ToDateTime(new TimeOnly(20, 7)));

        best!.Start.Should().Be(D.AddDays(1).ToDateTime(new TimeOnly(7, 0)));
        best.CostKr.Should().Be(0.50);
        (best.Start - D.ToDateTime(new TimeOnly(20, 7))).TotalHours.Should().BeLessThan(PriceModel.SearchHours);
    }

    [Test]
    public void Cheapest_from_now_can_be_now() =>
        PriceModel.CheapestFrom(Day(D, h => h >= 20 ? 0.20 : 1.00), Spot, Wash, D.ToDateTime(new TimeOnly(20, 5)))!
            .Start.Should().Be(D.ToDateTime(new TimeOnly(20, 0)));

    [Test]
    public void Cheapest_with_the_night_finds_the_night_and_its_own_run_length()
    {
        // Tonight 02-03:30 is the cheapest - a 1.5 hour wash fits it exactly (user 2026-10-20: Asko, "also at night").
        var raw = Day(D, _ => 1.00).Concat(Day(D.AddDays(1), h => h is >= 2 and < 4 ? 0.20 : 1.00)).ToList();
        var quiet = new HouseholdSettings { ShowAllIn = false, QuietFromHour = 23, QuietToHour = 6 };
        var asko = new HomeMachine { Kind = HomeMachine.WashKind, Hours = 1.5, Kwh = 1.0 }.ToAppliance();

        var night = PriceModel.CheapestFrom(raw, quiet, asko, D.ToDateTime(new TimeOnly(22, 40)), night: true);
        night!.Start.Should().Be(D.AddDays(1).ToDateTime(new TimeOnly(2, 0)));
        night.End.Should().Be(D.AddDays(1).ToDateTime(new TimeOnly(3, 30)));
        night.CostKr.Should().Be(0.20);

        PriceModel.CheapestFrom(raw, quiet, asko, D.ToDateTime(new TimeOnly(22, 40)))!.Start.Hour.Should().NotBeInRange(0, 5);
    }

    [Test]
    public void A_machine_from_the_cookie_is_kept_within_sensible_bounds()
    {
        var m = new HomeMachine { Kind = "x", Hours = 9, Kwh = 0 }.Clean();
        (m.Kind, m.Hours, m.Kwh).Should().Be((HomeMachine.DishKind, HomeMachine.MaxHours, HomeMachine.MinKwh));
        new HomeMachine { Hours = 1.4 }.Clean().Hours.Should().Be(1.5);   // on the quarter-hour grid
        new HouseholdSettings().Dish.Kwh.Should().Be(0.54);
        new HouseholdSettings().Wash.IsWash.Should().BeTrue();
    }
}
