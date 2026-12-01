using ITMartinSalg.Domain;

namespace ITMartinSalg.Application;

// What the use cases need from the outside world. Implemented in ITMartinSalg.Infrastructure.

/// <summary>Lager (the stock), server to server: what is for sale, and booking a paid sale. Throws SalgException when
/// Lager does not answer.</summary>
public interface IStockGateway
{
    /// <summary>Where a person opens Lager (https://lager.bogshoppen.dk) - the Ordrer page links to the items there.</summary>
    string PublicBase { get; }
    /// <summary>Things for sale of these kinds (null = all), new or used (null = both), every word in the search text,
    /// sorted (ShopSorts), one page.</summary>
    Task<StockPage> ListedAsync(IReadOnlyCollection<string>? kinds, string? usage, string text, string sort, int skip, int take, CancellationToken ct,
        string? band = null, IReadOnlyCollection<string>? categories = null, string? language = null, string? genre = null);
    /// <summary>Things for sale per genre (Genres) of these kinds / categories / language - the genre buttons (2026-11-07).</summary>
    Task<Dictionary<string, int>> PerGenreAsync(IReadOnlyCollection<string>? kinds, CancellationToken ct, string? band = null,
        IReadOnlyCollection<string>? categories = null, string? language = null);
    /// <summary>Things for sale per kind.</summary>
    Task<Dictionary<string, int>> PerKindAsync(CancellationToken ct, string? band = null);
    /// <summary>Things for sale per main category (ProductTypes), in one language (Languages) or all.</summary>
    Task<Dictionary<string, int>> PerCategoryAsync(CancellationToken ct, string? band = null, string? language = null);
    /// <summary>Copies for sale - a counted lot counts every copy (2026-11-28).</summary>
    Task<int> CopiesAsync(CancellationToken ct);
    /// <summary>Subgroups (series, artist) of these kinds and/or this category with at least 2 things.</summary>
    Task<List<ShopGroup>> GroupsAsync(IReadOnlyCollection<string>? kinds, CancellationToken ct, string? band = null, IReadOnlyCollection<string>? categories = null,
        string? language = null, string? genre = null);
    /// <summary>Things per deal (ShopDeals), by name.</summary>
    Task<Dictionary<string, int>> DealsAsync(CancellationToken ct);
    /// <summary>Null = not for sale (sold, on an auction, gone).</summary>
    Task<StockItemPage?> ItemAsync(int id, CancellationToken ct);
    /// <summary>The ones of these that are for sale.</summary>
    Task<List<StockItem>> ByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);
    /// <summary>"Fundet i kasserne": the things a person chose for the front page, with their proof.</summary>
    Task<List<StockItemPage>> FeaturedAsync(int max, CancellationToken ct);
    Task<byte[]?> PhotoAsync(int id, CancellationToken ct);
    /// <summary>Photo n (2.. = the extra photos of the same thing).</summary>
    Task<byte[]?> PhotoAsync(int id, int n, CancellationToken ct) => n <= 1 ? PhotoAsync(id, ct) : Task.FromResult<byte[]?>(null);
    /// <summary>A paid sale: the copies leave the stock. The same sale twice changes nothing.</summary>
    Task BookAsync(StockSale sale, CancellationToken ct);
}

/// <summary>Stripe Checkout (hosted page: card, MobilePay - whatever the Stripe account has switched on).</summary>
public interface IPaymentGateway
{
    bool Enabled { get; }
    /// <summary>Starts a checkout for one order. Returns Stripe's id and the page to send the buyer to.</summary>
    Task<(string CheckoutId, string Url)> StartAsync(Order order, string description, string successUrl, string cancelUrl,
        int shippingKr, string pickup, CancellationToken ct);
    Task<PaymentState> StateAsync(string checkoutId, CancellationToken ct);
}

public interface IOrderRepository
{
    /// <summary>With its lines.</summary>
    Task AddAsync(Order order, CancellationToken ct);
    Task UpdateAsync(Order order, CancellationToken ct);
    Task<Order?> GetAsync(int id, CancellationToken ct);
    Task<Order?> ByTokenAsync(string token, CancellationToken ct);
    /// <summary>Waiting for payment, or paid while Lager does not know yet.</summary>
    Task<List<Order>> OpenAsync(CancellationToken ct);
    /// <summary>Copies reserved per item right now (lines of pending, not expired orders).</summary>
    Task<Dictionary<int, int>> ReservedAsync(IReadOnlyCollection<int> itemIds, DateTime utcNow, CancellationToken ct);
    Task<List<Order>> RecentAsync(int max, CancellationToken ct);
    /// <summary>A customer's pack reservations, newest first.</summary>
    Task<List<Order>> ByCustomerAsync(string customer, int max, CancellationToken ct);
}

/// <summary>Kunder, the Kundekartotek for all apps (2026-10-21): a paid order makes the buyer a customer there - as a
/// buyer, NOT as a yes to offers. Never throws: what Kunder does not take now waits in an outbox.</summary>
public interface ICustomerRecord
{
    Task BoughtAsync(Order order, CancellationToken ct);
}

/// <summary>The day offers (Salg's Tilbud page).</summary>
public interface ICampaignRepository
{
    Task<List<Campaign>> AllAsync(CancellationToken ct);
    /// <summary>Adds (Id 0) or updates.</summary>
    Task SaveAsync(Campaign campaign, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
}

/// <summary>The "interessant" marks from the marketplace.</summary>
public interface IInterestRepository
{
    Task<Interest?> FindAsync(string customer, int itemId, CancellationToken ct);
    Task AddAsync(Interest interest, CancellationToken ct);
    Task RemoveAsync(Interest interest, CancellationToken ct);
    /// <summary>Marks per item (items without marks are left out).</summary>
    Task<Dictionary<int, int>> CountsAsync(IReadOnlyCollection<int> itemIds, CancellationToken ct);
    Task<List<int>> MineAsync(string customer, CancellationToken ct);
    /// <summary>The most marked items: count, and when the last mark came.</summary>
    Task<List<(int ItemId, int Count, DateTime LastAt)>> TopAsync(int max, CancellationToken ct);
}

/// <summary>The marketplace's offers: Byd (one per customer per thing) and Mit bundt.</summary>
public interface IOfferRepository
{
    Task<Bid?> BidAsync(string customer, int itemId, CancellationToken ct);
    /// <summary>Adds (Id 0) or updates.</summary>
    Task SaveBidAsync(Bid bid, CancellationToken ct);
    Task<List<Bid>> MyBidsAsync(string customer, CancellationToken ct);
    Task<List<Bid>> AllBidsAsync(CancellationToken ct);
    Task AddBundleAsync(BundleOffer bundle, CancellationToken ct);
    Task<List<BundleOffer>> BundlesAsync(CancellationToken ct);
    Task<BundleOffer?> BundleAsync(int id, CancellationToken ct);
    Task<List<BundleOffer>> BundlesOfAsync(string customer, CancellationToken ct);
    Task SaveBundleAsync(BundleOffer bundle, CancellationToken ct);
}

/// <summary>Settings the use cases read (Salg__* in magic.env).</summary>
public sealed record SalgOptions
{
    /// <summary>The key bogshoppen.dk sends (Salg__ShopKey) - its calls to /api/butik/* need it.</summary>
    public string ShopKey { get; init; } = "";
    /// <summary>Suggested prices from here up need a person's price before Køb nu (Salg__ShopAutoMaxKr).</summary>
    public int ShopAutoMaxKr { get; init; } = Shop.DefaultAutoMaxKr;
    /// <summary>Shipping with PostNord, kr (Salg__ShopShippingKr). 0 = pickup only.</summary>
    public int ShopShippingKr { get; init; }
    /// <summary>Where and how to pick up (Salg__ShopPickup), shown at checkout. Empty = no pickup.</summary>
    public string ShopPickup { get; init; } = "";
}

/// <summary>A message for the person, in Danish - shown as it is.</summary>
public sealed class SalgException(string message) : Exception(message);

/// <summary>The photo of a market sale without search (Order.FreeAtMarket), by the order's id.</summary>
public interface IMarketPhotos
{
    Task SaveAsync(int orderId, Stream photo, CancellationToken ct);
    Task<byte[]?> GetAsync(int orderId, CancellationToken ct);
}
