using FluentAssertions;
using ITMartinElPriser.Domain;
using NUnit.Framework;

namespace ITMartinElPriser.Tests;

public class ForecastTests
{
    // Band 0.9-1.1 around 1.0: each side 0.1 wide.
    private static ForecastCheck Check(double actual, int ahead = 3) => new(ahead, 1.0, 0.9, 1.1, actual);

    [Test]
    public void Needed_is_how_many_band_sides_the_real_price_was_away()
    {
        ForecastBand.Needed(Check(1.0)).Should().Be(0);
        ForecastBand.Needed(Check(1.05)).Should().BeApproximately(0.5, 1e-9);
        ForecastBand.Needed(Check(0.7)).Should().BeApproximately(3, 1e-9);
    }

    [Test]
    public void Stretch_makes_nine_of_ten_hours_fall_inside()
    {
        // 1000 hours missing by 0.1 x 1..10 band sides; 90 % are covered at a stretch of 9.
        var checks = Enumerable.Range(0, 1000).Select(i => Check(1.0 + 0.1 * (i % 10 + 1))).ToList();
        var k = ForecastBand.Stretch(checks);
        k.Should().BeApproximately(9, 1e-9);
        checks.Count(c => ForecastBand.Needed(c) <= k).Should().Be(900);
    }

    [Test]
    public void Too_few_checks_use_the_measured_fallback_and_never_narrow_below_the_source()
    {
        ForecastBand.Stretch([Check(1.3)]).Should().Be(ForecastBand.FallbackStretch);
        ForecastBand.Stretch(Enumerable.Repeat(Check(1.0), 500)).Should().Be(1);
    }

    [Test]
    public void A_one_sided_band_still_widens_on_both_sides()
    {
        // High = the middle (seen in the real data): the up side gets a quarter of the band.
        var (low, high) = ForecastBand.Widen(2.0, 1.6, 2.0, 2);
        low.Should().BeApproximately(1.2, 1e-9);
        high.Should().BeApproximately(2.2, 1e-9);
    }

    [Test]
    public void Days_after_the_last_known_are_priced_for_the_household_with_the_interval()
    {
        var issued = new DateOnly(2026, 12, 2);
        var hours = Enumerable.Range(0, 3 * 24)
            .Select(i => new ForecastHour(issued.AddDays(1).ToDateTime(TimeOnly.MinValue).AddHours(i), 1.0, 0.8, 1.2)).ToList();
        var stretch = new Stretches(2, new Dictionary<int, double> { [3] = 3 }, 1000, 0.6);
        var s = new HouseholdSettings { ShowAllIn = false };

        var days = ForecastBand.Price(new ForecastRun(issued, hours), stretch, s, lastKnown: issued.AddDays(1));

        days.Select(d => d.Date).Should().Equal(issued.AddDays(2), issued.AddDays(3));
        days[0].Hours.Should().HaveCount(24);
        days[0].AvgLow.Should().BeApproximately(1.0 - 2 * 0.2, 1e-9);   // D+2: the overall stretch
        days[1].AvgHigh.Should().BeApproximately(1.0 + 3 * 0.2, 1e-9);  // D+3: its own
        days[1].Avg.Should().BeApproximately(1.0, 1e-9);
    }
}
