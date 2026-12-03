using FluentAssertions;
using ITMartinElPriser.Domain;
using NUnit.Framework;

namespace ITMartinElPriser.Tests;

public class DayLevelTests
{
    // 30 ordinary days around 2 kr.
    private static List<double> Month(double around = 2.0) => [.. Enumerable.Range(0, 30).Select(i => around + (i % 5 - 2) * 0.1)];

    [Test]
    public void A_day_far_above_every_day_of_the_month_is_extremely_dear()
    {
        var a = DayLevel.For(3.0, Month())!;
        a.IsExtremelyDear.Should().BeTrue();
        a.DearerThan.Should().Be(30);
        a.NormalAvg.Should().BeApproximately(2.0, 1e-9);
    }

    [Test]
    public void An_ordinary_day_is_normal()
    {
        DayLevel.For(2.05, Month())!.Kind.Should().Be(DayKind.Normal);
    }

    [Test]
    public void The_dearest_day_of_a_flat_month_is_not_extreme()
    {
        // Dearer than all 30 days, but only 12 % above normal.
        DayLevel.For(2.25, Month())!.Kind.Should().Be(DayKind.Normal);
    }

    [Test]
    public void Too_few_days_give_no_answer()
    {
        DayLevel.For(5, [.. Month().Take(DayLevel.MinDays - 1)]).Should().BeNull();
    }

    [Test]
    public void Daily_averages_skip_days_with_missing_hours()
    {
        var s = new HouseholdSettings { ShowAllIn = false };
        var full = Enumerable.Range(0, 24).Select(h => new PricePoint { TimeDk = new DateTime(2026, 12, 1, h, 0, 0), PriceKrPerKwh = 1.0 });
        var half = Enumerable.Range(0, 10).Select(h => new PricePoint { TimeDk = new DateTime(2026, 12, 2, h, 0, 0), PriceKrPerKwh = 9.0 });
        DayLevel.DailyAverages(full.Concat(half), s).Should().HaveCount(1);
    }

    private static ForecastDayView Day(double low, double mid, double high) =>
        new(new DateOnly(2026, 12, 5), [new ForecastHourView(new DateTime(2026, 12, 5, 12, 0, 0), mid, low, high)]);

    [Test]
    public void Forecast_says_cheaper_or_dearer_only_when_the_whole_interval_is_on_one_side()
    {
        DayLevel.Compare(Day(2.0, 2.5, 3.0), 4.0).Should().Be(ForecastVerdict.Cheaper);
        DayLevel.Compare(Day(4.5, 5.0, 6.0), 4.0).Should().Be(ForecastVerdict.Dearer);
        // The middle is cheaper, but the interval reaches above today: honest answer = uncertain.
        DayLevel.Compare(Day(2.0, 3.0, 4.5), 4.0).Should().Be(ForecastVerdict.Uncertain);
    }

    [Test]
    public void Dear_day_advice_says_one_thing_and_trusts_real_prices_over_the_guess()
    {
        var dl = new DayLevelAnswer(DayKind.ExtremelyDear, 4.0, 2.5, 29, 30);
        DayLevel.DearDayAdvice(dl, 3.0, null).Should().Contain("i morgen er billigere (snit 3,00 kr)");
        DayLevel.DearDayAdvice(dl, 3.9, Day(1.0, 1.5, 2.0)).Should().Be("Vent med det, der kan vente – og brug de billigste timer.");
        DayLevel.DearDayAdvice(dl, null, Day(2.0, 2.5, 3.0)).Should().Contain("i morgen ser billigere ud");
        DayLevel.DearDayAdvice(dl, null, Day(2.0, 3.0, 4.5)).Should().Be("Vent med det, der kan vente – og brug de billigste timer.");
    }
}
