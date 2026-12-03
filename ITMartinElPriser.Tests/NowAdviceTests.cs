using FluentAssertions;
using ITMartinElPriser.Domain;
using NUnit.Framework;

namespace ITMartinElPriser.Tests;

public class NowAdviceTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 18, 0, 0);
    private static RunOption Run(DateTime start, double kr) => new(start, start.AddHours(2), kr, kr / 1.0);

    [Test]
    public void Much_cheaper_tonight_says_wait_and_when()
    {
        var a = NowAdvice.Decide(Run(Now, 4.00), Run(new(2026, 12, 4, 3, 0, 0), 2.00), 0.9, "Start opvasken", true, Now);
        a.Level.Should().Be(NowLevel.Wait);
        a.Word.Should().Be("Vent");
        a.Action.Should().Be("Start opvasken i nat kl. 03:00 – så sparer du 2,00 kr.");
    }

    [Test]
    public void A_little_cheaper_later_is_not_worth_waiting()
    {
        var a = NowAdvice.Decide(Run(Now, 4.00), Run(Now.AddHours(3), 3.80), 0.9, "Start opvasken", true, Now);
        a.Level.Should().Be(NowLevel.Dear);
        a.Word.Should().Be("Dyrt nu");
        a.Action.Should().Be("Start opvasken nu – det bliver kun 0,20 kr billigere senere.");
    }

    [Test]
    public void Ten_percent_of_a_few_oere_is_not_worth_a_timer()
    {
        var a = NowAdvice.Decide(Run(Now, 0.30), Run(Now.AddHours(3), 0.25), 0.5, "Start opvasken", true, Now);
        a.Level.Should().Be(NowLevel.Mid);
    }

    [Test]
    public void Cheapest_now_says_start_now()
    {
        var a = NowAdvice.Decide(Run(Now, 2.00), Run(Now, 2.00), 0.1, "Lad bilen", true, Now);
        a.Word.Should().Be("Billigt nu");
        a.Action.Should().Be("Lad bilen nu – det bliver ikke billigere.");
    }

    [Test]
    public void A_kettle_never_waits()
    {
        var a = NowAdvice.Decide(Run(Now, 0.50), Run(Now.AddHours(8), 0.10), 0.95, "Kog vandet", false, Now);
        a.Level.Should().Be(NowLevel.Dear);
        a.Action.Should().Be("Kog vandet nu – 0,50 kr.");
    }

    [TestCase(2026, 12, 3, 22, 45, "kl. 22:45")]
    [TestCase(2026, 12, 4, 3, 0, "i nat kl. 03:00")]
    [TestCase(2026, 12, 4, 13, 15, "i morgen kl. 13:15")]
    public void When_is_said_in_plain_words(int y, int mo, int d, int h, int mi, string expected) =>
        NowAdvice.When(new DateTime(y, mo, d, h, mi, 0), Now).Should().Be(expected);

    [Test]
    public void After_midnight_a_cheap_hour_the_same_night_is_still_tonight() =>
        NowAdvice.When(new DateTime(2026, 12, 4, 4, 0, 0), new DateTime(2026, 12, 4, 1, 0, 0)).Should().Be("i nat kl. 04:00");
}
