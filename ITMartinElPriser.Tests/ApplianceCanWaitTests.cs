using ITMartinElPriser.Domain;
using NUnit.Framework;

namespace ITMartinElPriser.Tests;

// "Kan vente" + "Vis på forsiden" (user 2026-12-04): the front page only asks about machines that can be started later,
// unless the household chooses otherwise.
public class ApplianceCanWaitTests
{
    [TestCase("Opvaskemaskine", true)]
    [TestCase("Vaskemaskine", true)]
    [TestCase("Tørretumbler (kondens)", true)]
    [TestCase("Ovn (1 time)", false)]
    [TestCase("Kogeplade/induktion (aftensmad)", false)]
    [TestCase("Elkedel (1 liter)", false)]
    public void Machines_that_can_be_started_later_can_wait(string name, bool canWait) =>
        Assert.That(new Appliance { Name = name }.CanWait, Is.EqualTo(canWait));

    [Test]
    public void The_households_own_choice_wins_over_the_default()
    {
        Assert.That(new Appliance { Name = "Ovn" }.ShownOnFrontPage, Is.False);
        Assert.That(new Appliance { Name = "Ovn", OnFrontPage = true }.ShownOnFrontPage, Is.True);
        Assert.That(new Appliance { Name = "Opvaskemaskine", OnFrontPage = false }.ShownOnFrontPage, Is.False);
        Assert.That(new Appliance { Name = "Opvaskemaskine", OnFrontPage = false }.Clone().OnFrontPage, Is.False);
    }
}
