using FluentAssertions;
using ITMartinHjem.Domain;
using NUnit.Framework;

namespace ITMartinHjem.Tests;

// Christmas on bogshoppen.dk (2026-11-30): on by the date by itself, 25 November - 26 December.
public class JulRulesTests
{
    [TestCase(2026, 11, 24, false)] [TestCase(2026, 11, 25, true)] [TestCase(2026, 12, 24, true)] [TestCase(2026, 12, 26, true)]
    [TestCase(2026, 12, 27, false)] [TestCase(2027, 1, 2, false)] [TestCase(2027, 7, 1, false)]
    public void Christmas_is_on_from_25_november_to_26_december(int y, int m, int d, bool on) =>
        JulRules.On(new DateTime(y, m, d)).Should().Be(on);

    [Test]
    public void Days_to_christmas_eve()
    {
        JulRules.DaysToEve(new DateTime(2026, 11, 30)).Should().Be(24);
        JulRules.DaysToEve(new DateTime(2026, 12, 24)).Should().Be(0);
        JulRules.DaysToEve(new DateTime(2026, 12, 25)).Should().BeNull();
    }
}
