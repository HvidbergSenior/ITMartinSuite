using FluentAssertions;
using ITMartinHjem.Domain;

namespace ITMartinHjem.Tests;

public class PauseRulesTests
{
    [Test]
    public void Closed_all_of_December_2026_and_open_again_on_New_Years_Day()
    {
        PauseRules.Closed(new DateTime(2026, 11, 30)).Should().BeFalse();
        PauseRules.Closed(new DateTime(2026, 12, 1)).Should().BeTrue();
        PauseRules.Closed(new DateTime(2026, 12, 31, 23, 59, 0)).Should().BeTrue();
        PauseRules.Closed(new DateTime(2027, 1, 1)).Should().BeFalse();
    }

    [Test]
    public void Both_sites_say_the_a_kasse_and_the_same_CVR()
    {
        PauseRules.BogshoppenText.Should().ContainEquivalentOf("a-kasse").And.Contain("samme CVR");
        PauseRules.ItMartinText.Should().ContainEquivalentOf("a-kasse").And.Contain("samme CVR");
    }

    [Test]
    public async Task In_December_no_log_in_bid_or_star_reaches_Kunder_or_Salg()
    {
        var market = new ITMartinHjem.Application.MarketUseCases(null!, null!, null, () => new DateTime(2026, 12, 10));
        (await market.LoginAsync("48217730")).Error.Should().Be(PauseRules.Message);
        (await market.BidAsync("48217730", 1, 50)).Error.Should().Be(PauseRules.Message);
        (await market.ToggleAsync("48217730", 1)).Error.Should().Be(PauseRules.Message);
        (await market.ItemOfferAsync("48217730", 1, 50)).Error.Should().Be(PauseRules.Message);
    }
}
