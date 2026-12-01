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
}
