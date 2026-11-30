using FluentAssertions;
using ITMartinHjem.Application;
using ITMartinVarer.Contracts;
using NUnit.Framework;

namespace ITMartinHjem.Tests;

// Julekalenderen (2026-11-30, "a different offer each day... 24 different"): never worse than the normal pack.
public class JulCalendarTests
{
    [Test]
    public void There_are_24_days_and_every_offer_gives_more_for_the_same_price()
    {
        JulCalendar.Days.Should().HaveCount(24);
        JulCalendar.Days.Select(d => d.Day).Should().Equal(Enumerable.Range(1, 24));
        foreach (var day in JulCalendar.Days)
            foreach (var (name, count) in day.Counts)
            {
                var deal = ShopDeals.Named(name);
                deal.Should().NotBeNull($"day {day.Day} names a real pack");
                count.Should().BeGreaterThan(deal!.Steps[0].Count, $"day {day.Day} is better than normal");
            }
    }

    [Test]
    public void Outside_1_to_24_december_every_pack_is_normal()
    {
        JulCalendar.Today(new DateTime(2026, 11, 30)).Should().BeNull();
        JulCalendar.Today(new DateTime(2026, 12, 25)).Should().BeNull();
        JulCalendar.Count(ShopDeals.CdPerPiece, new DateTime(2026, 11, 30)).Should().Be(10);
    }

    [Test]
    public void On_1_december_cds_are_13_for_100()
    {
        var day = new DateTime(2026, 12, 1);
        JulCalendar.Count(ShopDeals.CdPerPiece, day).Should().Be(13);
        JulCalendar.Count(ShopDeals.FilmPack, day).Should().Be(10);
        JulCalendar.PieceKr(ShopDeals.CdPerPiece, day).Should().Be(7);
        JulCalendar.Today(new DateTime(2026, 12, 24))!.Counts[ShopDeals.BookPack.Name].Should().Be(5);
    }
}
