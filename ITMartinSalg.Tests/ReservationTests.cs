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
}
