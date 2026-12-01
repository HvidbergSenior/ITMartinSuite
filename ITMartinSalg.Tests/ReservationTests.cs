using FluentAssertions;
using ITMartinSalg.Application;
using ITMartinSalg.Domain;
using ITMartinSalg.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Moq;

namespace ITMartinSalg.Tests;

// The 7-day pack reservation (2026-12-01): "Send pakken til os" on bogshoppen.dk holds the copies for the customer -
// off the shop and other packs - until Solgt, Frigiv or 7 days (the terms on /handelsbetingelser promise it).
public class ReservationTests
{
    private SqliteConnection _conn = null!;
    private TestDbFactory Factory => new(_conn);
    private FakeStock _stock = null!;
    private static readonly DateTimeOffset Monday = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);
    private const string Customer = "12345678";

    [SetUp]
    public void Open()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        using var db = Factory.CreateDbContext();
        SalgDbInitializer.Upgrade(db);
        _stock = new FakeStock();
    }

    [TearDown]
    public void Close() => _conn.Dispose();

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private ShopUseCases Make(DateTimeOffset at) => new(_stock, new OrderRepository(Factory), Mock.Of<IPaymentGateway>(), new CampaignRepository(Factory),
        Mock.Of<ICustomerRecord>(), new InterestRepository(Factory), new SalgOptions(), new Clock(at));

    private StockItem Film(string title, int qty = 1)
    {
        var i = _stock.Add(Kinds.Dvd, title, qty: qty);
        _stock.Items[_stock.Items.IndexOf(i)] = i = i with { Deal = ITMartinVarer.Contracts.ShopDeals.FilmPack.Name };
        return i;
    }

    private static ShopReserve Pack(params (int Id, int Count)[] lines) =>
        new(Customer, "Anna", "anna@test.dk", 100, lines.Select(l => new ShopReserveLine(l.Id, l.Count)).ToList());

    [Test]
    public async Task A_sent_pack_is_held_7_days_and_leaves_the_shop()
    {
        var a = Film("Alien");
        var b = Film("Blade Runner");
        var shop = Make(Monday);

        var answer = await shop.ReserveAsync(Pack((a.Id, 1)));

        answer.Ok.Should().BeTrue();
        answer.Until.Should().Be(Monday.UtcDateTime.AddDays(7));
        (await shop.SearchAsync("", null)).Select(i => i.Id).Should().Equal(b.Id);   // Alien is gone from the shop
        var order = (await shop.RecentOrdersAsync()).Single();
        (order.IsReservation, order.Customer, order.Email, order.Kr, order.Status).Should().Be((true, Customer, "anna@test.dk", 100, OrderStatuses.Pending));
        _stock.Booked.Should().BeEmpty();   // only held - nothing sold yet
    }

    [Test]
    public async Task A_copy_held_for_one_customer_cannot_go_in_anothers_pack()
    {
        var a = Film("Alien");
        var b = Film("Blade Runner");
        var shop = Make(Monday);
        (await shop.ReserveAsync(Pack((a.Id, 1)))).Ok.Should().BeTrue();

        var second = await shop.ReserveAsync(Pack((a.Id, 1), (b.Id, 1)));

        second.Ok.Should().BeFalse();
        second.Gone.Should().Equal(a.Id);
        second.Error.Should().Contain("taget af en anden");
        (await shop.RecentOrdersAsync()).Should().ContainSingle();   // nothing half-held
        (await shop.ReserveAsync(Pack((b.Id, 1)))).Ok.Should().BeTrue();   // send again without it
    }

    [Test]
    public async Task A_pile_holds_as_many_copies_as_the_pack_and_no_more_than_are_left()
    {
        var pile = Film("Blandede film", qty: 15);
        var shop = Make(Monday);

        (await shop.ReserveAsync(Pack((pile.Id, 10)))).Ok.Should().BeTrue();
        (await shop.ItemAsync(pile.Id))!.Value.Item.Available.Should().Be(5);
        (await shop.ReserveAsync(Pack((pile.Id, 10)))).Gone.Should().Equal(pile.Id);
        (await shop.ReserveAsync(Pack((pile.Id, 5)))).Ok.Should().BeTrue();
    }

    [Test]
    public async Task After_7_days_the_things_come_back_by_themselves()
    {
        var a = Film("Alien");
        await Make(Monday).ReserveAsync(Pack((a.Id, 1)));

        var later = Make(Monday.AddDays(7).AddMinutes(1));
        (await later.SearchAsync("alien", null)).Should().ContainSingle();   // free again already
        (await later.SyncAsync()).Should().Be(1);                           // and the job marks it Udløbet
        (await later.RecentOrdersAsync()).Single().Status.Should().Be(OrderStatuses.Expired);
        _stock.Booked.Should().BeEmpty();
    }

    [Test]
    public async Task Frigiv_puts_the_things_back_at_once()
    {
        var a = Film("Alien");
        var shop = Make(Monday);
        await shop.ReserveAsync(Pack((a.Id, 1)));
        var id = (await shop.RecentOrdersAsync()).Single().Id;

        await shop.ReleaseAsync(id);

        (await shop.SearchAsync("alien", null)).Should().ContainSingle();
        (await shop.RecentOrdersAsync()).Single().Status.Should().Be(OrderStatuses.Cancelled);
        await shop.Invoking(s => s.SellReservedAsync(id, 0)).Should().ThrowAsync<SalgException>();
    }

    [Test]
    public async Task Solgt_books_every_copy_in_Lager_at_the_pack_price()
    {
        var a = Film("Alien");
        var b = Film("Blade Runner");
        var shop = Make(Monday);
        await shop.ReserveAsync(Pack((a.Id, 1), (b.Id, 1)));
        var id = (await shop.RecentOrdersAsync()).Single().Id;

        await shop.SellReservedAsync(id, 0);

        var order = (await shop.RecentOrdersAsync()).Single();
        (order.Status, order.PaidKr, order.StockBooked).Should().Be((OrderStatuses.PickedUp, 100, true));
        var sale = _stock.Booked.Single();
        sale.Buyer.Should().Be("Anna");
        sale.Lines.Select(l => l.ItemId).Should().BeEquivalentTo([a.Id, b.Id]);
        sale.Lines.Should().OnlyContain(l => l.How.StartsWith("i en pakke for "));
    }

    [Test]
    public async Task Only_a_logged_in_customer_can_reserve()
    {
        var a = Film("Alien");
        var answer = await Make(Monday).ReserveAsync(Pack((a.Id, 1)) with { Customer = "" });
        answer.Ok.Should().BeFalse();
        answer.Error.Should().Contain("8 cifre");
    }

    // ---- the pile in the customer's Snak room (2026-12-01) ----

    [Test]
    public async Task Taking_a_film_out_puts_it_back_in_the_shop_and_counts_the_pack_again()
    {
        var films = Enumerable.Range(1, 10).Select(n => Film($"Film {n}")).ToList();
        var shop = Make(Monday);
        var id = (await shop.ReserveAsync(Pack(films.Select(f => (f.Id, 1)).ToArray()))).OrderId;
        (await shop.PilesAsync(Customer)).Single().Kr.Should().Be(100);   // 10 for 100 kr

        var a = await shop.PileActAsync(id, "fjern", new(Customer, films[0].Id));

        a.Ok.Should().BeTrue();
        a.Pile!.Lines.Should().HaveCount(9);
        a.Pile.Kr.Should().Be(90);   // 9 pieces at 10 kr - not a full pack any more
        a.Said.Should().StartWith("Kunden tog Film 1 ud");
        (await shop.SearchAsync("film 1", null)).Should().Contain(i => i.Id == films[0].Id);   // back in the shop
    }

    [Test]
    public async Task A_customer_only_touches_their_own_pile_and_cannot_sell_it()
    {
        var a = Film("Alien");
        var shop = Make(Monday);
        var id = (await shop.ReserveAsync(Pack((a.Id, 1)))).OrderId;

        (await shop.PileActAsync(id, "fjern", new("99999999", a.Id))).Error.Should().Be("Bunken findes ikke.");
        (await shop.PileActAsync(id, "solgt", new(Customer))).Ok.Should().BeFalse();
        (await shop.PileActAsync(id, "sted", new(Customer, Text: "hos mig"))).Ok.Should().BeFalse();
    }

    [Test]
    public async Task Martin_sets_where_and_when_the_customer_says_it_fits_and_the_last_thing_out_ends_the_pile()
    {
        var a = Film("Alien");
        var shop = Make(Monday);
        var id = (await shop.ReserveAsync(Pack((a.Id, 1)))).OrderId;

        (await shop.PileActAsync(id, "sted", new("", Text: "Hos mig, torsdag kl. 16"))).Said.Should().Contain("torsdag kl. 16");
        var ok = await shop.PileActAsync(id, "passer", new(Customer));
        (ok.Pile!.Meeting, ok.Pile.MeetingOk).Should().Be(("Hos mig, torsdag kl. 16", true));

        var gone = await shop.PileActAsync(id, "fjern", new("", a.Id, "kunne ikke finde den"));
        gone.Said.Should().Contain("Martin tog Alien ud af bunken – kunne ikke finde den").And.Contain("tom");
        gone.Pile!.Open.Should().BeFalse();
        (await shop.PileActAsync(id, "passer", new(Customer))).Ok.Should().BeFalse();   // nothing to change any more
    }

    [Test]
    public async Task Solgt_from_the_room_books_only_what_is_left()
    {
        var a = Film("Alien");
        var b = Film("Blade Runner");
        var shop = Make(Monday);
        var id = (await shop.ReserveAsync(Pack((a.Id, 1), (b.Id, 1)))).OrderId;
        await shop.PileActAsync(id, "fjern", new(Customer, a.Id));

        var sold = await shop.PileActAsync(id, "solgt", new(""));

        sold.Pile!.Status.Should().Be(OrderStatuses.PickedUp);
        _stock.Booked.Single().Lines.Select(l => l.ItemId).Should().Equal(b.Id);
    }
}
