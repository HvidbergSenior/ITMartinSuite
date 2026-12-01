using ITMartinSalg.Domain;

namespace ITMartinSalg.Application;

// ShopItem / ShopProof / ShopMarket / ShopQuote are the shapes bogshoppen.dk gets (ITMartinVarer.Contracts) - the same
// as when Lager answered them, so Hjem only changed its URL and key.

/// <summary>The shop on bogshoppen.dk: the marketplace by product type, the price promise with its proof links, today's
/// offers, and Køb nu for one thing or a basket through Stripe. What is for sale comes from Lager; the rules (the Køb nu
/// price, what a basket costs today, what a sale may do next) are in the Domain; this only fetches, asks them and saves.</summary>
public sealed class ShopUseCases(IStockGateway stock, IOrderRepository orders, IPaymentGateway payments, ICampaignRepository campaigns,
    ICustomerRecord customers, IInterestRepository interests, SalgOptions options, TimeProvider clock)
{
    public const int MaxResults = 60;
    /// <summary>A basket is at most this many things (a bundle is 10 - room for a few bundles).</summary>
    public const int MaxBasket = 50;

    /// <summary>Stripe keys are in, and there is a way to get the thing (shipping or pickup).</summary>
    public bool CanPay => payments.Enabled && (options.ShopShippingKr > 0 || options.ShopPickup != "");

    public string LagerBase => stock.PublicBase;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<List<ShopItem>> SearchAsync(string? text, string? kind, CancellationToken ct = default) =>
        (await MarketAsync(null, kind, null, text, ShopSorts.Title, 0, ct)).Items;

    /// <summary>The marketplace (user 2026-10-20: "a place where they easily can see products in different categories"):
    /// the product types with how much is for sale in each, today's offers, and one page of things - of one type, one
    /// kind or everything, matching the search.</summary>
    public async Task<ShopMarket> MarketAsync(string? type, string? kind, string? usage, string? text, string? sort, int page, CancellationToken ct = default,
        string? price = null, string? language = null, IReadOnlyCollection<string>? categories = null, string? genre = null)
    {
        // Each deal and "Ingen pris endnu" are categories of their own across every kind (ShopDeals, user 2026-10-31); a
        // product type shows only its priced things outside the deals. Alle (no type) = everything.
        var band = ShopDeals.Named(type)?.Name ?? (type == ShopDeals.NoPriceName ? ShopDeals.NoPrice : type == ShopDeals.UnsureName ? ShopDeals.Unsure
            : type == ShopDeals.RareName ? ShopDeals.Rare : ShopDeals.Single);
        var across = band != ShopDeals.Single;
        // A price band (ShopDeals.Prices) narrows the own-priced things - not a deal or Ingen pris endnu.
        var withPrice = !across && price == ShopDeals.WithPrice;
        var priced = !across && (withPrice || ShopDeals.PriceBand(price) is not null);
        if (priced) band = withPrice ? ShopDeals.Single : price!;
        // A product type is a main category (Lager's Item.Category, 2026-11-03: kind + series + year - Gamle blade are the blade
        // before 1990), so it is asked for as one; a kind narrows inside it. A language (Dansk/Engelsk) narrows everything.
        IReadOnlyCollection<string>? kinds = !string.IsNullOrWhiteSpace(kind) ? [Kinds.Normalise(kind)] : null;
        // One or more categories at once (user 2026-11-03: "Interested in books and dvds... Only those products"); a type
        // that is a category counts as one.
        var chosen = (categories ?? []).Where(ProductTypes.All.Contains).Distinct().ToList();
        if (!across && !string.IsNullOrWhiteSpace(type) && ProductTypes.All.Contains(type) && !chosen.Contains(type)) chosen.Add(type);
        IReadOnlyCollection<string>? cats = !across && chosen.Count > 0 ? chosen : null;
        var lang = Languages.Normalise(language) is { Length: > 0 } l ? l : null;
        // A genre (Genres, 2026-11-07: "danktop, indie, pop") narrows a shop whose categories have genres.
        var genreShop = !across && cats is { Count: > 0 } && cats.All(c => Genres.For(c).Length > 0);
        var g = genreShop ? Genres.Normalise(genre, cats) : null;
        var found = await stock.ListedAsync(kinds, string.IsNullOrWhiteSpace(usage) ? null : Usages.Normalise(usage), (text ?? "").Trim(),
            ShopSorts.All.Contains(sort) ? sort! : ShopSorts.Newest, Math.Max(0, page) * MaxResults, MaxResults, ct,
            kinds is null && cats is null && !across && !priced ? null : band, cats, lang, g);
        // The genre buttons' counts: the shop / subcategory without the genre itself.
        var genres = genreShop ? await stock.PerGenreAsync(kinds, ct, band, cats, lang) : null;
        var perCategory = await stock.PerCategoryAsync(ct, ShopDeals.Single, lang);
        var types = ProductTypes.All.Select(t => new ShopType(t, perCategory.GetValueOrDefault(t))).Where(t => t.Count > 0).ToList();
        var deals = await stock.DealsAsync(ct);
        // A per-piece deal (the 3 kr Anders And bin) is not a category - its things are not on the page, its packs are.
        types.AddRange(ShopDeals.Known.Where(d => !d.EveryPrice && deals.GetValueOrDefault(d.Name) > 0).Select(d => new ShopType(d.Name, deals[d.Name])));
        var packs = ShopDeals.Active.Where(d => d.EveryPrice).SelectMany(d => d.Packs(deals.GetValueOrDefault(d.Name))).ToList();
        var unpriced = (await stock.PerKindAsync(ct, ShopDeals.NoPrice)).Values.Sum();
        if (unpriced > 0) types.Add(new ShopType(ShopDeals.NoPriceName, unpriced));
        var unsure = (await stock.PerKindAsync(ct, ShopDeals.Unsure)).Values.Sum();
        if (unsure > 0) types.Add(new ShopType(ShopDeals.UnsureName, unsure));
        // Sjældne first (user 2026-11-02: "make these products in a categroy i can see").
        var rare = (await stock.PerKindAsync(ct, ShopDeals.Rare)).Values.Sum();
        if (rare > 0) types.Insert(0, new ShopType(ShopDeals.RareName, rare));
        // Subgroups only inside one type or kind - for everything at once they would be too many to read.
        // Subgroups only inside ONE category or kind - for several at once they would be too many to read.
        var groups = kinds is null && cats is not { Count: 1 } ? [] : await stock.GroupsAsync(kinds, ct, band, cats, lang, g);
        // Held for a customer (Køb nu being paid, or a 7-day pack reservation): not on the shop until it comes back.
        var items = (await ViewsAsync(found.Items, ct)).Where(i => i.Available > 0 || i.ForShow).ToList();
        return new ShopMarket(CanPay, types, await TodayAsync(ct), items, found.Total, groups, packs, genres);
    }

    /// <summary>The overview: each main category with things for sale (own price), its count and its first few - dearest
    /// first, so the interesting ones show. Andet has no section (it is found by the search).</summary>
    public async Task<ShopOverview> OverviewAsync(int perShelf = 6, CancellationToken ct = default)
    {
        perShelf = Math.Clamp(perShelf, 1, 12);
        // Counted with the things in a mixed deal (2026-11-21, user "Why diferent count?": the DVD deal made Film 45 instead of
        // ~740 and the total 1,712) - they are on the page one by one. The pictures stay the dearest single-priced ones.
        var counts = await stock.PerCategoryAsync(ct, null);
        var shelves = new List<ShopShelf>();
        foreach (var t in ProductTypes.All.Where(t => t != ProductTypes.Andet && counts.GetValueOrDefault(t) > 0))
        {
            var found = await stock.ListedAsync(null, null, "", ShopSorts.Dearest, 0, perShelf, ct, ShopDeals.Single, [t]);
            shelves.Add(new ShopShelf(t, counts[t], (await ViewsAsync(found.Items, ct)).Where(i => i.Available > 0 || i.ForShow).ToList()));
        }
        var deals = await stock.DealsAsync(ct);
        var packs = ShopDeals.Active.Where(d => d.EveryPrice).SelectMany(d => d.Packs(deals.GetValueOrDefault(d.Name))).ToList();
        // The shops' subcategories (2026-11-03): counts per kind and per language, so an empty one is not shown.
        var perKind = await stock.PerKindAsync(ct, null);
        var perLanguage = new Dictionary<string, Dictionary<string, int>>();
        foreach (var lang in ShopFamilies.All.SelectMany(f => f.Subs).Select(s => s.Language).OfType<string>().Distinct())
            perLanguage[lang] = await stock.PerCategoryAsync(ct, null, lang);
        return new ShopOverview(shelves, packs, perKind, perLanguage, await stock.CopiesAsync(ct));
    }

    /// <summary>Today's offers, as the buyer reads them.</summary>
    public async Task<List<ShopOffer>> TodayAsync(CancellationToken ct = default) =>
        (await campaigns.AllAsync(ct)).Where(c => c.On(Today)).Select(c => new ShopOffer(c.Name, c.Text, c.When)).ToList();

    public async Task<(ShopItem Item, List<ShopProof> Proof)?> ItemAsync(int id, CancellationToken ct = default)
    {
        if (await stock.ItemAsync(id, ct) is not { } page) return null;
        return ((await ViewsAsync([page.Item], ct))[0], page.Proof);
    }

    /// <summary>"Fundet i kasserne" on both front pages: the chosen items, each with its proof links ("kan også købes her").</summary>
    public async Task<List<(ShopItem Item, List<ShopProof> Proof)>> FeaturedAsync(int max = 12, CancellationToken ct = default)
    {
        var chosen = await stock.FeaturedAsync(max, ct);
        var views = await ViewsAsync(chosen.Select(c => c.Item).ToList(), ct);
        return chosen.Select((c, n) => (views[n], c.Proof)).ToList();
    }

    public Task<byte[]?> PhotoAsync(int id, CancellationToken ct = default) => stock.PhotoAsync(id, ct);
    public Task<byte[]?> PhotoAsync(int id, int n, CancellationToken ct = default) => stock.PhotoAsync(id, n, ct);

    /// <summary>The basket priced for today: what each thing costs with today's offers, and the ones that are gone
    /// (sold, reserved, no price) - the basket page shows them so the buyer knows.</summary>
    public async Task<ShopQuote> QuoteAsync(IReadOnlyList<int> itemIds, CancellationToken ct = default)
    {
        var (lines, gone) = await BasketAsync(itemIds, ct);
        var basket = lines.Select(l => new BasketLine(l.Item.Id, l.Item.Kind, l.Kr, l.Item.Usage)).ToList();
        var priced = QuantityRabat.Apply(Campaigns.Price(basket, await campaigns.AllAsync(ct), Today), basket);
        var count = priced.Lines.Count;
        return new ShopQuote(CanPay,
            priced.Lines.Select((p, n) => new ShopQuoteLine(p.ItemId, lines[n].Item.Line, p.ListKr, p.Kr, p.Offer)).ToList(),
            priced.Total, priced.Saved, await TodayAsync(ct), gone.Select(g => g.Id).Distinct().ToList(),
            new ShopRabat(count, QuantityRabat.PercentFor(count), QuantityRabat.Next(count)?.More, QuantityRabat.Next(count)?.Percent,
                QuantityRabat.Steps.Select(s => new ShopRabatStep(s.From, s.Percent)).ToList()));
    }

    /// <summary>Køb nu for one thing.</summary>
    public Task<string> BuyAsync(int id, string siteBase, CancellationToken ct = default) => BuyAsync([id], siteBase, ct);

    /// <summary>Køb nu for a basket: today's offers applied, every copy reserved, and Stripe's payment page returned.
    /// Refused when something in it is gone - the buyer sees the basket again first.</summary>
    public async Task<string> BuyAsync(IReadOnlyList<int> itemIds, string siteBase, CancellationToken ct = default)
    {
        if (!CanPay) throw new SalgException("Betaling er ikke slået til endnu. Skriv til os, så finder vi ud af det.");
        var (lines, gone) = await BasketAsync(itemIds, ct);
        if (lines.Count == 0 && gone.Count == 0) throw new SalgException("Kurven er tom.");
        if (gone.Count > 0) throw new SalgException(itemIds.Count == 1 ? gone[0].Why : "Noget i kurven er lige blevet solgt eller reserveret. Se kurven igen.");
        var basket = lines.Select(l => new BasketLine(l.Item.Id, l.Item.Kind, l.Kr, l.Item.Usage)).ToList();
        var priced = QuantityRabat.Apply(Campaigns.Price(basket, await campaigns.AllAsync(ct), Today), basket);
        var order = Order.For(lines.Select((l, n) => (l.Item, priced.Lines[n])).ToList(), Now);
        await orders.AddAsync(order, ct);
        var site = siteBase.TrimEnd('/');
        var back = itemIds.Count == 1 ? $"{site}/varer/{itemIds[0]}" : $"{site}/kurv";
        var (checkoutId, url) = await payments.StartAsync(order, $"{order.Lines.Count} ting fra Bogshoppen",
            $"{site}/varer/koebt?ordre={order.Token}", back, options.ShopShippingKr, options.ShopPickup, ct);
        order.CheckoutId = checkoutId;
        await orders.UpdateAsync(order, ct);
        return url;
    }

    /// <summary>The buyer is back from Stripe: paid -> the copies leave the stock.</summary>
    public async Task<Order?> ConfirmAsync(string token, CancellationToken ct = default)
    {
        if (await orders.ByTokenAsync(token, ct) is not { } order) return null;
        await CheckAsync(order, ct);
        return order;
    }

    /// <summary>Every open order: paid ones are booked in Lager, expired ones free their copies, and a paid one Lager
    /// did not get (it was down) is sent again. Returns how many changed.</summary>
    public async Task<int> SyncAsync(CancellationToken ct = default)
    {
        var changed = 0;
        foreach (var o in await orders.OpenAsync(ct))
            if (await CheckAsync(o, ct)) changed++;
        return changed;
    }

    public Task<List<Order>> RecentOrdersAsync(CancellationToken ct = default) => orders.RecentAsync(200, ct);

    // ---- the 7-day pack reservation (2026-12-01, promised on /handelsbetingelser) ----

    /// <summary>At most this many copies in one reservation (a few whole piles).</summary>
    public const int MaxReserved = 300;
    // Two customers sending the last copy at the same moment: one at a time, so a copy is never held twice.
    private static readonly SemaphoreSlim ReserveGate = new(1, 1);

    /// <summary>"Send pakken til os": every picked copy is held for the customer for 7 days - it leaves the shop and other
    /// packs. Refused as a whole when one of them is gone (another customer got it first) - Gone says which, so the page
    /// can take them out and the customer sends again.</summary>
    public async Task<ShopReserveAnswer> ReserveAsync(ShopReserve r, CancellationToken ct = default)
    {
        if (r.Customer.Length != 8 || !r.Customer.All(char.IsDigit)) return new(false, "Log ind med dit nummer (8 cifre) for at bestille.");
        var want = (r.Lines ?? []).Where(l => l.ItemId > 0).GroupBy(l => l.ItemId).Select(g => (Id: g.Key, Count: Math.Max(1, g.Sum(l => Math.Max(1, l.Count))))).ToList();
        if (want.Count == 0) return new(false, "Læg mindst én ting i pakken først.");
        if (want.Sum(w => w.Count) > MaxReserved) return new(false, $"Højst {MaxReserved} ting i én bestilling.");
        await ReserveGate.WaitAsync(ct);
        try
        {
            var found = (await stock.ByIdsAsync(want.Select(w => w.Id).ToList(), ct)).ToDictionary(i => i.Id);
            var held = await orders.ReservedAsync(found.Keys.ToList(), Now, ct);
            var picks = new List<(StockItem, int, int)>();
            var gone = new List<int>();
            foreach (var (id, count) in want)
            {
                if (found.GetValueOrDefault(id) is { ForShow: false } item && Shop.BuyNowKr(item, options.ShopAutoMaxKr) is { } kr
                    && item.Quantity - held.GetValueOrDefault(id) >= count)
                    picks.Add((item, count, kr));
                else gone.Add(id);
            }
            if (gone.Count > 0)
                return new(false, gone.Count == 1 ? "Én af tingene er lige blevet taget af en anden. Vi har fjernet den fra din pakke – send igen."
                    : $"{gone.Count} af tingene er lige blevet taget af en anden. Vi har fjernet dem fra din pakke – send igen.", Gone: gone);
            var order = Order.Reservation(picks, r.Customer, r.Name ?? "", r.Contact ?? "", r.Kr, Now);
            await orders.AddAsync(order, ct);
            return new(true, null, order.Id, order.ExpiresAt);
        }
        finally { ReserveGate.Release(); }
    }

    /// <summary>Solgt: the customer got the pack and paid - Lager takes the copies out (kr 0 = the pack price).</summary>
    public async Task SellReservedAsync(int orderId, int kr, CancellationToken ct = default)
    {
        await StepAsync(orderId, o => o.SellReserved(kr, Now), ct);
        if (await orders.GetAsync(orderId, ct) is { } order) await CheckAsync(order, ct);
    }

    /// <summary>Frigiv: the copies are back in the shop at once.</summary>
    public Task ReleaseAsync(int orderId, CancellationToken ct = default) => StepAsync(orderId, o => o.Release(), ct);

    // ---- the pile in the customer's Snak room (2026-12-01): both see it, both act on it ----

    /// <summary>A customer's piles, newest first (open ones and the last few that ended).</summary>
    public async Task<List<ShopPile>> PilesAsync(string customer, CancellationToken ct = default) =>
        (await orders.ByCustomerAsync(customer, 10, ct)).Select(Pile).ToList();

    /// <summary>One action on a pile. Customer "" = Martin; a customer may only touch their own pile, and only take out, cancel and
    /// say "Det passer". Said = the line for the room's chat.</summary>
    public async Task<ShopPileAnswer> PileActAsync(int orderId, string act, ShopPileAction a, CancellationToken ct = default)
    {
        var who = (a.Customer ?? "").Trim();
        var martin = who == "";
        if (await orders.GetAsync(orderId, ct) is not { IsReservation: true } order || (!martin && order.Customer != who))
            return new(false, "Bunken findes ikke.");
        string said;
        try
        {
            switch (act)
            {
                case "fjern":
                    var name = order.RemoveItem(a.ItemId, Now);
                    said = $"{(martin ? "Martin" : "Kunden")} tog {name} ud af bunken{(martin && !string.IsNullOrWhiteSpace(a.Text) ? $" – {a.Text.Trim()}" : "")}. "
                        + (order.Status == OrderStatuses.Cancelled ? "Bunken er tom nu." : $"Nu {order.Kr} kr.");
                    break;
                case "annuller":
                    order.Release();
                    said = martin ? "Martin har frigivet bunken – tingene er tilbage i butikken." : "Kunden vil ikke have bunken alligevel – tingene er tilbage i butikken.";
                    break;
                case "passer":
                    if (martin) return new(false, "Det er kunden, der siger det passer.");
                    order.ConfirmMeeting();
                    said = $"Det passer: {order.Meeting}";
                    break;
                case "sted":
                    if (!martin) return new(false, "Det er Martin, der skriver hvor og hvornår – skriv dit ønske i chatten.");
                    order.SetMeeting(a.Text);
                    said = $"Hvor og hvornår: {order.Meeting}. Tryk Det passer, eller skriv, hvis det ikke passer.";
                    break;
                case "solgt":
                    if (!martin) return new(false, "Kun Martin kan sige, at den er solgt.");
                    order.SellReserved(a.Kr, Now);
                    said = $"Solgt og betalt: {order.PaidKr} kr. Tak for handlen!";
                    break;
                default:
                    return new(false, "Det kan man ikke her.");
            }
        }
        catch (InvalidOperationException ex) { return new(false, ex.Message); }
        await orders.UpdateAsync(order, ct);
        if (order.NeedsBooking) await CheckAsync(order, ct);
        return new(true, null, Pile(order), said);
    }

    private static ShopPile Pile(Order o) => new(o.Id, o.Status, o.Status == OrderStatuses.Pending, o.Kr, o.CreatedAt, o.ExpiresAt, o.Meeting, o.MeetingOk,
        o.Held.GroupBy(l => (l.ItemId, l.Line, l.Offer)).Select(g => new ShopPileLine(g.Key.ItemId, g.Key.Line, g.Count(), g.Key.Offer)).ToList(), o.PaidKr);

    // ---- after payment: Pakket -> Sendt / Afhentet (Salg's Ordrer page) ----

    public Task PackAsync(int orderId, CancellationToken ct = default) => StepAsync(orderId, o => o.Pack(Now), ct);
    public Task SendAsync(int orderId, string tracking, CancellationToken ct = default) => StepAsync(orderId, o => o.Send(tracking, Now), ct);
    public Task PickedUpAsync(int orderId, CancellationToken ct = default) => StepAsync(orderId, o => o.PickUp(Now), ct);
    public Task UndoAsync(int orderId, CancellationToken ct = default) => StepAsync(orderId, o => o.Undo(), ct);

    private async Task StepAsync(int orderId, Action<Order> step, CancellationToken ct)
    {
        var order = await orders.GetAsync(orderId, ct) ?? throw new SalgException("Ordren findes ikke.");
        try { step(order); }
        catch (InvalidOperationException ex) { throw new SalgException(ex.Message); }
        await orders.UpdateAsync(order, ct);
    }

    // The loppemarked (user 2026-10-31: "on salg I ONLY need a way to make a sale so that it will disappear in produkter and
    // be registered with price").

    /// <summary>The things for sale that match, A-Z - what is on bogshoppen.dk/produkter.</summary>
    public async Task<List<StockItem>> FindForSaleAsync(string text, CancellationToken ct = default) =>
        text.Trim().Length < 2 ? [] : (await stock.ListedAsync(null, null, text.Trim(), ShopSorts.Title, 0, 20, ct)).Items;

    /// <summary>Sold at the market for kr: saved as a done sale and Lager is told at once (the last copy = Solgt, gone from
    /// the products). If Lager does not answer, the job tells it again - the sale is saved first.</summary>
    public async Task<Order> SellAtMarketAsync(int itemId, int kr, CancellationToken ct = default)
    {
        var item = (await stock.ByIdsAsync([itemId], ct)).FirstOrDefault() ?? throw new SalgException("Varen findes ikke længere – måske er den solgt.");
        Order order;
        try { order = Order.AtMarket(item, kr, Now); }
        catch (InvalidOperationException ex) { throw new SalgException(ex.Message); }
        await orders.AddAsync(order, ct);
        await CheckAsync(order, ct);
        return order;
    }

    /// <summary>The market sales, newest first.</summary>
    public async Task<List<Order>> MarketSalesAsync(CancellationToken ct = default) =>
        (await orders.RecentAsync(500, ct)).Where(o => o.Channel == SaleChannels.Market).ToList();

    private async Task<bool> CheckAsync(Order order, CancellationToken ct)
    {
        var changed = false;
        if (order.Status == OrderStatuses.Pending)
        {
            var state = order.CheckoutId == "" ? new PaymentState(false, order.ExpiresAt < Now) : await payments.StateAsync(order.CheckoutId, ct);
            if (state.Paid) order.Pay(state, Now);
            else if (state.Expired) order.Expire();
            else return false;
            await orders.UpdateAsync(order, ct);
            if (state.Paid) await customers.BoughtAsync(order, ct);   // the buyer is a customer in Kunder (not a yes to offers)
            changed = true;
        }
        if (!order.NeedsBooking) return changed;
        // The payment is saved first: if Lager is down now, the next round sends the sale again (Lager books it once).
        try { await stock.BookAsync(order.Sale(), ct); }
        catch (SalgException) { return changed; }
        order.StockBooked = true;
        await orders.UpdateAsync(order, ct);
        return true;
    }

    // The basket's things with their Køb nu price; a copy is gone when it is sold, reserved by someone paying, has no
    // price, or the basket asks for more copies than are free.
    private async Task<(List<(StockItem Item, int Kr)> Lines, List<(int Id, string Why)> Gone)> BasketAsync(IReadOnlyList<int> itemIds, CancellationToken ct)
    {
        var ids = itemIds.Take(MaxBasket).ToList();
        var found = (await stock.ByIdsAsync(ids.Distinct().ToList(), ct)).ToDictionary(i => i.Id);
        var reserved = await orders.ReservedAsync(found.Keys.ToList(), Now, ct);
        var taken = new Dictionary<int, int>();
        var lines = new List<(StockItem, int)>();
        var gone = new List<(int, string)>();
        foreach (var id in ids)
        {
            string? why = null;
            int kr = 0;
            if (found.GetValueOrDefault(id) is not { } item) why = "Varen er desværre solgt.";
            else if (item.ForShow) why = "Varen er kun til visning og kan ikke købes.";
            else if (Shop.BuyNowKr(item, options.ShopAutoMaxKr) is not { } price) why = "Varen har ikke en fast pris endnu.";
            else if (item.Quantity - reserved.GetValueOrDefault(id) - taken.GetValueOrDefault(id) <= 0)
                why = "En anden er ved at betale for den lige nu. Prøv igen om en halv time.";
            else kr = price;
            if (why is not null) { gone.Add((id, why)); continue; }
            taken[id] = taken.GetValueOrDefault(id) + 1;
            lines.Add((found[id], kr));
        }
        return (lines, gone);
    }

    private async Task<List<ShopItem>> ViewsAsync(IReadOnlyList<StockItem> list, CancellationToken ct)
    {
        if (list.Count == 0) return [];
        var reserved = await orders.ReservedAsync(list.Select(i => i.Id).ToList(), Now, ct);
        var marked = await interests.CountsAsync(list.Select(i => i.Id).Distinct().ToList(), ct);
        var offers = await campaigns.AllAsync(ct);
        return list.Select(i =>
        {
            var buyNow = Shop.BuyNowKr(i, options.ShopAutoMaxKr);
            // Unsure what it is = no price and no reference until a person has looked (Ikke tjekket endnu).
            var unsure = i.Confidence < Shop.MinConfidence && i.PriceKr is null;
            // Interesting (50 kr+ or a mark, no own price): no automatic price and no reference until a person has looked.
            var assess = !i.ForShow && ShopDeals.Assess(i.PriceKr, i.HintKr, i.Badge);
            var day = buyNow is { } kr ? Campaigns.DayPrice(i.Kind, i.Usage, kr, offers, Today) : null;
            var dayOffer = day is null ? "" : Campaigns.DayOffer(i.Kind, i.Usage, offers, Today)!.Text;
            // Unsure but in a pack (2026-11-28): sold as what the photo shows.
            var line = unsure && buyNow is not null ? $"{i.Line} – se billedet" : i.Line;
            return new ShopItem(i.Id, i.Kind, line, i.Title, i.Interest, i.Condition, i.Year, buyNow, i.HintKr is > 0 && !unsure && !assess ? i.HintKr : null,
                Math.Max(0, i.Quantity - reserved.GetValueOrDefault(i.Id)), i.HasPhoto,
                ProductTypes.For(i.Kind), day, dayOffer, i.Badge, i.Usage, i.ForShow, marked.GetValueOrDefault(i.Id), unsure || assess ? null : i.Reference, i.Deal, assess, i.Seller, i.Photos, unsure ? null : i.NewReference);
        }).ToList();
    }
}
