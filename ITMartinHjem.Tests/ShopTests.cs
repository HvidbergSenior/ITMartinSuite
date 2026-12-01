using FluentAssertions;
using ITMartinHjem.Application;

namespace ITMartinHjem.Tests;

public class ShopTests
{
    private sealed class FakeLager(bool down = false) : IShopGateway
    {
        public int Buys;
        private static ShopItem Mort => new(1, "Bog", "Mort · Terry Pratchett", "Mort", "", "God", 1987, 80, 80, 1, false);
        public Task<(bool CanPay, List<ShopItem> Items)> SearchAsync(string? text, string? kind, CancellationToken ct = default) =>
            down ? throw new HttpRequestException() : Task.FromResult((true, new List<ShopItem> { Mort }));
        public Task<(bool CanPay, ShopItem Item, List<ShopProof> Proof)?> ItemAsync(int id, CancellationToken ct = default) =>
            Task.FromResult<(bool, ShopItem, List<ShopProof>)?>((true, Mort, []));
        public Task<byte[]?> PhotoAsync(int id, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public Task<List<(ShopItem Item, List<ShopProof> Proof)>> FeaturedAsync(CancellationToken ct = default) =>
            down ? throw new HttpRequestException() : Task.FromResult(new List<(ShopItem, List<ShopProof>)> { (Mort, []) });
        public Task<(string? Url, string? Error)> BuyAsync(int id, string siteBase, CancellationToken ct = default)
        {
            Buys++;
            return Task.FromResult<(string?, string?)>(("https://checkout.stripe.com/x", null));
        }
        public Task<ShopOrder?> OrderAsync(string token, CancellationToken ct = default) => Task.FromResult<ShopOrder?>(null);
        public Task<ShopOverview> OverviewAsync(int perShelf, CancellationToken ct = default) =>
            down ? throw new HttpRequestException() : Task.FromResult(new ShopOverview([new ShopShelf("Bøger", 1, [Mort])], []));
        public Task<ShopMarket> MarketAsync(string? type, string? kind, string? usage, string? text, string? sort, int page, CancellationToken ct = default, string? price = null, string? language = null, IReadOnlyCollection<string>? categories = null, string? genre = null) =>
            down ? throw new HttpRequestException() : Task.FromResult(new ShopMarket(true, [new ShopType("Bøger", 1)], [], [Mort], 1));
        public Task<ShopQuote> QuoteAsync(IReadOnlyList<int> itemIds, CancellationToken ct = default) =>
            down ? throw new HttpRequestException() : Task.FromResult(new ShopQuote(true, [new ShopQuoteLine(1, Mort.Line, 80, 40, "50 % på bøger")], 40, 40, [], []));
        public Task<(string? Url, string? Error)> BuyBasketAsync(IReadOnlyList<int> itemIds, string siteBase, CancellationToken ct = default)
        {
            Buys++;
            return Task.FromResult<(string?, string?)>(("https://checkout.stripe.com/kurv", null));
        }
    }

    [Test]
    public async Task The_marketplace_and_basket_hide_payment_until_the_seller_is_named_and_survive_Lager_being_down()
    {
        var lager = new FakeLager();
        var nameless = new ShopUseCases(lager, new ShopSeller("", "", "", "a@b.dk", ""));
        (await nameless.MarketAsync(null, null, null, null, null, 0)).Market!.CanPay.Should().BeFalse();
        (await nameless.QuoteAsync([1]))!.CanPay.Should().BeFalse();
        (await nameless.BuyBasketAsync([1], "https://bogshoppen.dk")).Error.Should().NotBeNull();
        lager.Buys.Should().Be(0);

        var named = new ShopUseCases(lager, new ShopSeller("ITMartin", "46253442", "", "a@b.dk", ""));
        (await named.MarketAsync(null, null, null, null, null, 0)).Market!.CanPay.Should().BeTrue();
        (await named.QuoteAsync([1]))!.Total.Should().Be(40);
        (await named.QuoteAsync([]))!.Lines.Should().BeEmpty();
        (await named.BuyBasketAsync([1], "https://bogshoppen.dk")).Url.Should().EndWith("/kurv");

        var down = new ShopUseCases(new FakeLager(down: true), new ShopSeller("ITMartin", "46253442", "", "", ""));
        (await down.MarketAsync(null, null, null, null, null, 0)).Error.Should().Be(ShopUseCases.Unreachable);
        (await down.QuoteAsync([1])).Should().BeNull();
    }

    [Test]
    public async Task Buy_now_stays_hidden_until_the_seller_is_named_by_company_and_CVR()
    {
        var lager = new FakeLager();
        var nameless = new ShopUseCases(lager, new ShopSeller("", "", "", "a@b.dk", ""));
        (await nameless.SearchAsync("mort", null)).CanBuy.Should().BeFalse();
        (await nameless.BuyAsync(1, "https://bogshoppen.dk")).Error.Should().NotBeNull();
        lager.Buys.Should().Be(0);

        var named = new ShopUseCases(lager, new ShopSeller("Firma", "12345678", "", "a@b.dk", ""));
        (await named.SearchAsync("mort", null)).CanBuy.Should().BeTrue();
        (await named.BuyAsync(1, "https://bogshoppen.dk")).Url.Should().StartWith("https://checkout.stripe.com");
    }

    [Test]
    public async Task Lager_down_gives_a_message_not_an_error_page()
    {
        var (_, items, error) = await new ShopUseCases(new FakeLager(down: true), new ShopSeller("F", "1", "", "", "")).SearchAsync("x", null);
        items.Should().BeEmpty();
        error.Should().Be(ShopUseCases.Unreachable);
    }
}

// The shop stays closed until Martin has tested it (user 2026-10-21) - only his preview cookie opens it.
public class ShopVisibilityTests
{
    [Test]
    public void Closed_unless_switched_on_or_the_right_preview_code()
    {
        var closed = new ShopVisibility(false, "proeve-2026");
        closed.Visible(null).Should().BeFalse();
        closed.Visible("forkert").Should().BeFalse();
        closed.Visible("proeve-2026").Should().BeTrue();
        new ShopVisibility(false, "").Visible("").Should().BeFalse();       // no code set = nobody
        new ShopVisibility(false, "kort").Visible("kort").Should().BeFalse();   // too short to be a code
        new ShopVisibility(true, "").Visible(null).Should().BeTrue();
    }

    [Test]
    public void Every_main_category_but_Andet_is_in_exactly_one_shop()
    {
        foreach (var t in ProductTypes.All.Where(t => t != ProductTypes.Andet))
            ShopFamilies.All.Count(f => f.Types.Contains(t)).Should().Be(1, t);
        ShopFamilies.For(ProductTypes.Andet).Should().BeNull();
        ShopFamilies.For(ProductTypes.Magic)!.Name.Should().Be("Kortshoppen");   // "and cards - magic"
    }

    [Test]
    public void Subcategories_stay_inside_their_shop()
    {
        foreach (var f in ShopFamilies.All)
            foreach (var sub in f.Subs)
            {
                if (sub.Category is { } c) f.Types.Should().Contain(c);
                if (sub.Kind is { } k) f.Types.Should().Contain(ProductTypes.For(k));
                if (sub.Language is { } l) Languages.All.Should().Contain(l);
            }
        ShopFamilies.All.Select(f => f.Slug).Should().OnlyHaveUniqueItems();
        ShopFamilies.BySlug("/film")!.Sub("dvd")!.Kind.Should().Be(Kinds.Dvd);
    }
}

public class PackPickTests
{
    [NUnit.Framework.Test]
    public void A_package_message_lists_each_pack_with_price_and_what_is_missing()
    {
        var bog = ITMartinVarer.Contracts.ShopDeals.BookPack.Name;
        var picks = new List<ITMartinHjem.Application.PackPick> { new(1, "Kristin Lavransdatter", bog), new(2, "Fruen fra Hamburg", bog), new(3, "Ikke i pakke", "") };
        var p = ITMartinHjem.Application.PackPicks.Progress(picks).Single();
        (p.Pieces, p.Missing, p.Kr).Should().Be((2, 1, 66));
        ITMartinHjem.Application.PackPicks.Progress([new(9, "Blandede Anders And-blade", ITMartinVarer.Contracts.ShopDeals.PerPiece.Name, 25)]).Single().Kr.Should().Be(100);
        var msg = ITMartinHjem.Application.PackPicks.Message(picks, "a@b.dk");
        msg.Should().Contain("Bøger: 3 for 100 kr – 2 stk. = 66 kr (mangler 1 for en hel pakke)").And.Contain("Kristin Lavransdatter (nr. 1)").And.NotContain("Ikke i pakke");
    }
}

public class ShopCacheTests
{
    private sealed class CountingLager : IShopGateway
    {
        public int Calls;
        public Task<(bool CanPay, List<ShopItem> Items)> SearchAsync(string? text, string? kind, CancellationToken ct = default) => Task.FromResult((true, new List<ShopItem>()));
        public Task<(bool CanPay, ShopItem Item, List<ShopProof> Proof)?> ItemAsync(int id, CancellationToken ct = default) => Task.FromResult<(bool, ShopItem, List<ShopProof>)?>(null);
        public Task<byte[]?> PhotoAsync(int id, CancellationToken ct = default) => Task.FromResult<byte[]?>(null);
        public Task<List<(ShopItem Item, List<ShopProof> Proof)>> FeaturedAsync(CancellationToken ct = default) => Task.FromResult(new List<(ShopItem, List<ShopProof>)>());
        public Task<(string? Url, string? Error)> BuyAsync(int id, string siteBase, CancellationToken ct = default) => Task.FromResult<(string?, string?)>((null, "x"));
        public Task<ShopOrder?> OrderAsync(string token, CancellationToken ct = default) => Task.FromResult<ShopOrder?>(null);
        public Task<ShopOverview> OverviewAsync(int perShelf, CancellationToken ct = default) => Task.FromResult(new ShopOverview([], []));
        public Task<ShopMarket> MarketAsync(string? type, string? kind, string? usage, string? text, string? sort, int page, CancellationToken ct = default, string? price = null, string? language = null, IReadOnlyCollection<string>? categories = null, string? genre = null)
        {
            Calls++;
            return Task.FromResult(new ShopMarket(true, [], [], [], Calls));
        }
        public Task<ShopQuote> QuoteAsync(IReadOnlyList<int> itemIds, CancellationToken ct = default) => Task.FromResult(new ShopQuote(false, [], 0, 0, [], []));
        public Task<(string? Url, string? Error)> BuyBasketAsync(IReadOnlyList<int> itemIds, string siteBase, CancellationToken ct = default) => Task.FromResult<(string?, string?)>((null, "x"));
    }

    [Test]
    public async Task Pressing_the_same_shop_twice_asks_Salg_once_and_another_shop_asks_again()
    {
        var lager = new CountingLager();
        var cache = new ShopCache();
        var a = new ShopUseCases(lager, new ShopSeller("ITMartin", "46253442", "", "", ""), cache);
        var b = new ShopUseCases(lager, new ShopSeller("ITMartin", "46253442", "", "", ""), cache);   // another visitor
        await a.MarketAsync(null, null, null, null, "titel", 0, categories: ["Bøger"]);
        await b.MarketAsync(null, null, null, null, "titel", 0, categories: ["Bøger"]);
        lager.Calls.Should().Be(1);
        await b.MarketAsync(null, null, null, null, "titel", 0, categories: ["Film"]);
        lager.Calls.Should().Be(2);
    }
}
