using FluentAssertions;
using ITMartinSnak.Domain;

namespace ITMartinSnak.Tests;

// A Bogshoppen customer's room shows the pile (2026-12-01) - only a room made for one 8-digit kundenummer.
public class PileRulesTests
{
    private static Room RoomFor(string customerRef) => RoomRules.New("x", customerRef, DateTime.UtcNow);

    [Test]
    public void Only_a_bogshoppen_room_with_a_real_number_has_a_pile()
    {
        PileRules.CustomerOf(RoomFor(PileRules.RefFor("12345678"))).Should().Be("12345678");
        PileRules.CustomerOf(RoomFor("bogshoppen:1234")).Should().BeNull();
        PileRules.CustomerOf(RoomFor("bogshoppen:1234567x")).Should().BeNull();
        PileRules.CustomerOf(RoomFor("12345678")).Should().BeNull();   // a plain customer ref is not a Bogshoppen pile
    }

    [Test]
    public void Only_known_actions_are_passed_on()
    {
        PileRules.Acts.Should().BeEquivalentTo(["fjern", "annuller", "passer", "sted", "solgt"]);
        PileRules.Title("Anna").Should().Be("Bogshoppen · Anna");
    }

    [Test]
    public void Only_the_customers_pass_or_number_opens_the_room()
    {
        var r = RoomFor(PileRules.RefFor("12345678"));
        PileRules.Shut(r, null).Should().BeTrue();
        PileRules.Opens(r, "1234 5678", null).Should().BeTrue();   // typed with a space, as it is shown
        PileRules.Opens(r, "87654321", null).Should().BeFalse();
        PileRules.Opens(r, null, PileRules.Pass(r, "12345678")).Should().BeTrue();
        PileRules.Shut(r, PileRules.Pass(r, "12345678")).Should().BeFalse();
        PileRules.Shut(RoomFor(PileRules.RefFor("12345678")), PileRules.Pass(r, "12345678")).Should().BeTrue();   // another room's pass does not fit
        PileRules.Shut(RoomFor("itmartin.dk"), null).Should().BeFalse();   // other rooms are as before
    }

    [Test]
    public void The_customer_never_types_a_name()
    {
        var r = RoomRules.New(PileRules.Title("Anna"), PileRules.RefFor("12345678"), DateTime.UtcNow);
        PileRules.NameOf(r).Should().Be("Anna");
    }
}
