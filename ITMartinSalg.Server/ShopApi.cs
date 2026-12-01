using ITMartinSalg.Application;

namespace ITMartinSalg.Server;

// The API bogshoppen.dk (hjem-web) calls for the shop (2026-10-15 in Lager, moved to Salg 2026-10-21 with the same
// paths and shapes): the marketplace by product type, one item with its proof links, its photo, the basket priced with
// today's offers, Køb nu and the buyer's return. Only with the shop key (ShopHeaders.Key = Salg__ShopKey) - the check
// is in Program.cs. The answers are the
// shapes in ITMartinVarer.Contracts - never anything a buyer should not see. Each endpoint calls a use case.
public static class ShopApi
{
    public sealed record BasketIds(List<int> ItemIds);

    public static void MapShopApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/butik");

        api.MapGet("/soeg", async (string? q, string? art, ShopUseCases shop) =>
            new ShopSearch(shop.CanPay, await shop.SearchAsync(q, art)));

        api.MapGet("/marked", async (string? type, string? art, string? brugt, string? q, string? sort, int? side, string? pris, string? sprog, string[]? kategori, string? genre,
            ShopUseCases shop) =>
            await shop.MarketAsync(type, art, brugt, q, sort, side ?? 0, price: pris, language: sprog, categories: kategori, genre: genre));

        api.MapGet("/hylder", async (int? antal, ShopUseCases shop) => await shop.OverviewAsync(antal ?? 6));

        api.MapGet("/forside", async (ShopUseCases shop) =>
            new ShopFront(shop.CanPay, (await shop.FeaturedAsync()).Select(x => new ShopFeatured(x.Item, x.Proof)).ToList()));

        api.MapGet("/varer/{id:int}", async (int id, ShopUseCases shop) =>
            await shop.ItemAsync(id) is { } x ? Results.Ok(new ShopItemPage(shop.CanPay, x.Item, x.Proof)) : Results.NotFound());

        api.MapGet("/varer/{id:int}/foto", async (int id, int? n, ShopUseCases shop) =>
            await shop.PhotoAsync(id, n ?? 1) is { } jpeg ? Results.File(jpeg, "image/jpeg") : Results.NotFound());

        api.MapPost("/kurv", async (BasketIds body, ShopUseCases shop) => await shop.QuoteAsync(body.ItemIds ?? []));

        api.MapPost("/varer/{id:int}/koeb", (int id, ShopBuy body, ShopUseCases shop) => Buy(body.ItemIds is { Count: > 0 } ids ? ids : [id], body, shop));
        api.MapPost("/kurv/koeb", (ShopBuy body, ShopUseCases shop) => Buy(body.ItemIds ?? [], body, shop));

        // The 7-day pack reservation (2026-12-01): the site checked the kundenummer (login) first.
        api.MapPost("/reserver", async (ShopReserve body, ShopUseCases shop) =>
        {
            try { return Results.Ok(await shop.ReserveAsync(body)); }
            catch (SalgException ex) { return Results.Ok(new ShopReserveAnswer(false, ex.Message)); }
        });

        // The pile in the customer's Snak room (2026-12-01): Snak shows it and passes on what the customer or Martin does.
        api.MapGet("/bunker/{customer}", async (string customer, ShopUseCases shop) => new ShopPiles(await shop.PilesAsync(customer)));
        api.MapPost("/bunker/{id:int}/{act}", async (int id, string act, ShopPileAction body, ShopUseCases shop) => await shop.PileActAsync(id, act, body));

        // "Interessant" (2026-10-26): the site checked the kundenummer in Kunder before it calls these.
        api.MapPost("/varer/{id:int}/interessant", async (int id, ShopInterestMark body, InterestUseCases interest) =>
            await interest.ToggleAsync(body.Customer, id));

        api.MapGet("/interesse/{customer}", async (string customer, InterestUseCases interest) =>
            new ShopMine(await interest.MineAsync(customer)));

        // Byd + Mit bundt (2026-11-05): the site checked the kundenummer in Kunder first, like Interessant.
        api.MapPost("/varer/{id:int}/bud", async (int id, ShopBidPlace body, OfferUseCases offers) =>
        {
            var (ok, error) = await offers.BidAsync(body.Customer, id, body.MaxKr);
            return new ShopOfferAnswer(ok, error);
        });

        api.MapGet("/bud/{customer}", async (string customer, OfferUseCases offers) => new ShopMyBids(await offers.MyBidsAsync(customer)));

        api.MapPost("/bundt", async (ShopBundlePlace body, OfferUseCases offers) =>
        {
            return await offers.BundleAnswerAsync(body.Customer, body.ItemIds ?? [], body.Kr);
        });

        // Haggling (2026-11-21): the customer's bundles, and their answer to Martin's price.
        // Hvad syntes du? (2026-11-21): write one; the approved ones for the things on a page.
        api.MapPost("/varer/{id:int}/mening", async (int id, ShopVerdictPlace body, VerdictUseCases v) => await v.WriteAsync(id, body));
        api.MapGet("/meninger", async (string? ids, VerdictUseCases v) =>
            new ShopVerdicts(await v.ApprovedForAsync((ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var i) ? i : 0).Where(i => i > 0).ToList())));
        // Lån en konsol (2026-11-21).
        api.MapPost("/laan", async (ShopLoanPlace body, LoanUseCases loans) => await loans.AskAsync(body));
        api.MapGet("/laan/{customer}", async (string customer, LoanUseCases loans) => new ShopMyLoans(await loans.MineAsync(customer)));
        api.MapPost("/laan/{id:int}/aflys", async (int id, ShopBidPlace body, LoanUseCases loans) => await loans.CancelByCustomerAsync(id, body.Customer));
        api.MapPost("/varer/{id:int}/tilbud", async (int id, ShopBidPlace body, OfferUseCases offers) => await offers.ItemOfferAsync(body.Customer, id, body.MaxKr));
        api.MapGet("/bundter/{customer}", async (string customer, OfferUseCases offers) => new ShopMyBundles(await offers.MyBundlesAsync(customer)));
        api.MapPost("/bundt/{id:int}/svar", async (int id, ShopBundleReply body, OfferUseCases offers) => await offers.CustomerReplyAsync(id, body));

        api.MapGet("/ordrer/{token}", async (string token, ShopUseCases shop) =>
        {
            try
            {
                return await shop.ConfirmAsync(token) is { } o
                    ? Results.Ok(new ShopOrder(o.Status, o.Line, o.Kr, o.PaidKr, o.Delivery, o.Email, o.Tracking))
                    : Results.NotFound();
            }
            catch (SalgException ex) { return Results.Problem(ex.Message, statusCode: 503); }
        });
    }

    private static async Task<IResult> Buy(List<int> ids, ShopBuy body, ShopUseCases shop)
    {
        if (!Uri.TryCreate(body.SiteBase, UriKind.Absolute, out var site) || site.Scheme is not ("https" or "http"))
            return Results.BadRequest(new ShopBuyAnswer(null, "Ugyldig side."));
        try { return Results.Ok(new ShopBuyAnswer(await shop.BuyAsync(ids, site.GetLeftPart(UriPartial.Authority)), null)); }
        catch (SalgException ex) { return Results.BadRequest(new ShopBuyAnswer(null, ex.Message)); }
    }
}
