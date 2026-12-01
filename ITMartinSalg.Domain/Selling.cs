namespace ITMartinSalg.Domain;

// The shop on bogshoppen.dk (user 2026-10-15: "people search products ... So sales should be instant buy or bet").
// Split out of Lager 2026-10-21 ("one app one responsible"): Lager owns the things and whether they are for sale; Salg
// owns what they cost today, the orders and the payment. bogshoppen.dk only shows what Salg's shop API answers.
public static class Shop
{
    /// <summary>Suggested shop prices from this amount up need a person's price before Køb nu - a wrong match on an
    /// expensive item must never be sold cheaply (Salg__ShopAutoMaxKr).</summary>
    // 50 since 2026-11-03 (was 200): from ShopDeals.AssessFromKr a person sets the price ("All the interesting ones, should be
    // manually looked at by us").
    public const int DefaultAutoMaxKr = ShopDeals.AssessFromKr;

    /// <summary>Under this the AI was unsure what the thing is (StockItem.Confidence) - a person checks it first.</summary>
    public const double MinConfidence = 0.6;

    /// <summary>The Køb nu price: the price a person set, else the suggested shop price (Pricing.ShopPrice: 25 % under below 100 kr, else 10 %)
    /// when it is under autoMaxKr and the AI was sure what the thing is. Null = no Køb nu yet.</summary>
    public static int? BuyNowKr(StockItem i, int autoMaxKr)
    {
        if (i.ForShow) return null;   // a test box: only for show, never sold (user 2026-10-24)
        // A 100 kr pack (2026-11-28, "user should be able to pick which cds/books/dvds to be in package"): each piece its share.
        if (ITMartinVarer.Contracts.ShopDeals.Named(i.Deal) is { EveryPrice: true } pack) return pack.PieceKr;
        if (i.PriceKr is > 0) return i.PriceKr;
        if (i.Badge != "") return null;   // a mark (Guld, Sølv ...) = a person looks first
        if (i.HintKr is > 0 && i.HintKr < autoMaxKr && i.Confidence >= MinConfidence) return i.HintKr;
        return null;
    }
}

public static class SaleChannels
{
    public const string BuyNow = "Køb nu", Auction = "Auktion", Market = "Loppemarked", Reservation = "Pakke-reservation";
}

/// <summary>A sale: one or more copies, paid through Stripe Checkout (Køb nu). While it is pending, the copies are
/// reserved. After payment it goes Betalt -> Pakket -> Sendt (or Afhentet) - only forwards, one step at a time
/// (user 2026-10-20: "sold, packed, in storage or something"). Once paid, Lager is told the copies are sold
/// (StockBooked) - until Lager has said OK, it is tried again.</summary>
public sealed class Order
{
    /// <summary>Stripe's shortest checkout lifetime is 30 minutes.</summary>
    public static readonly TimeSpan PayWithin = TimeSpan.FromMinutes(30);

    public int Id { get; set; }
    public string Token { get; set; } = Guid.NewGuid().ToString("N");   // in the buyer's return link - ids are guessable
    public int ItemId { get; set; }              // the first line's item (orders before baskets had only this)
    public string Line { get; set; } = "";       // what was bought, as it was named then ("Mort + 2 andre")
    public int Kr { get; set; }                  // the total of the lines, offers included
    public string Status { get; set; } = OrderStatuses.Pending;
    public string Channel { get; set; } = SaleChannels.BuyNow;
    public string CheckoutId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public int PaidKr { get; set; }              // incl. shipping
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Address { get; set; } = "";
    public string Delivery { get; set; } = "";   // "Afhentning" / "Send med posten"
    /// <summary>The 8-digit kundenummer of a pack reservation ("" for Køb nu and market sales).</summary>
    public string Customer { get; set; } = "";
    /// <summary>Where and when the pack is handed over (Martin writes it), and the customer's "Det passer".</summary>
    public string Meeting { get; set; } = "";
    public bool MeetingOk { get; set; }
    public DateTime? PackedAt { get; set; }
    public DateTime? DoneAt { get; set; }        // sent or picked up
    public string Tracking { get; set; } = "";   // the parcel's track-and-trace number
    /// <summary>Lager has taken the paid copies out of the stock.</summary>
    public bool StockBooked { get; set; }
    public List<OrderLine> Lines { get; set; } = [];

    public bool Paid => OrderStatuses.IsPaid(Status);

    public bool Reserves(DateTime utcNow) => Status == OrderStatuses.Pending && ExpiresAt > utcNow;

    /// <summary>A new Køb nu for a priced basket. Throws when it is empty.</summary>
    public static Order For(IReadOnlyList<(StockItem Item, PricedLine Price)> lines, DateTime now)
    {
        if (lines.Count == 0) throw new InvalidOperationException("Kurven er tom.");
        var first = lines[0].Item.Line;
        return new Order
        {
            ItemId = lines[0].Item.Id,
            Line = lines.Count == 1 ? first : $"{first} + {lines.Count - 1} {(lines.Count == 2 ? "anden" : "andre")}",
            Kr = lines.Sum(l => l.Price.Kr),
            CreatedAt = now,
            ExpiresAt = now + PayWithin + TimeSpan.FromMinutes(1),
            Lines = lines.Select(l => new OrderLine
            {
                ItemId = l.Item.Id, Line = l.Item.Line, Kind = l.Item.Kind, Usage = l.Item.Usage, ListKr = l.Price.ListKr, Kr = l.Price.Kr,
                Offer = l.Price.Offer,
            }).ToList(),
        };
    }

    /// <summary>A sale at the loppemarked (user 2026-10-31: "on salg I ONLY need a way to make a sale so that it will disappear
    /// in produkter and be registered with price"): paid in cash and taken there and then - so it is done at once, and Lager
    /// is told like for any paid order. Kr = what it was sold for. Throws without a price or when nothing is left.</summary>
    public static Order AtMarket(StockItem item, int kr, DateTime now)
    {
        if (kr <= 0) throw new InvalidOperationException("Skriv prisen, den blev solgt for.");
        if (item.Quantity <= 0) throw new InvalidOperationException("Den er allerede solgt.");
        return new Order
        {
            ItemId = item.Id, Line = item.Line, Kr = kr, PaidKr = kr, Channel = SaleChannels.Market, Delivery = SaleChannels.Market,
            Status = OrderStatuses.PickedUp, CreatedAt = now, ExpiresAt = now, PaidAt = now, DoneAt = now,
            Lines = [new OrderLine { ItemId = item.Id, Line = item.Line, Kind = item.Kind, Usage = item.Usage, ListKr = item.PriceKr ?? item.HintKr ?? kr, Kr = kr }],
        };
    }

    /// <summary>A market sale without finding the thing (user 2026-10-31: "what about just take a picture on the product in
    /// salg?" -> "yes to free"): a photo and the price, no AI. Not tied to a thing in Lager, so nothing leaves the products
    /// and Lager is not told (StockBooked from the start). What = an optional word or two; else "Solgt uden søgning".</summary>
    public static Order FreeAtMarket(string what, int kr, DateTime now)
    {
        if (kr <= 0) throw new InvalidOperationException("Skriv prisen, den blev solgt for.");
        var line = string.IsNullOrWhiteSpace(what) ? FreeLine : what.Trim();
        return new Order
        {
            Line = line, Kr = kr, PaidKr = kr, Channel = SaleChannels.Market, Delivery = SaleChannels.Market, Status = OrderStatuses.PickedUp,
            CreatedAt = now, ExpiresAt = now, PaidAt = now, DoneAt = now, StockBooked = true,
            Lines = [new OrderLine { Line = line, ListKr = kr, Kr = kr }],
        };
    }

    public const string FreeLine = "Solgt uden søgning";

    /// <summary>How long a pack is held for the customer (the terms on /handelsbetingelser: 7 days).</summary>
    public static readonly TimeSpan HoldFor = TimeSpan.FromDays(7);

    /// <summary>A pack ordered on bogshoppen.dk (2026-12-01): no payment online - the copies are held for the customer for
    /// 7 days (Pending without a checkout, so they leave the shop like a Køb nu being paid), paid in cash or by bank transfer
    /// at the handover. Kr = the pack price the customer saw; each copy its piece price. Ends by Solgt, Frigiv or by itself.</summary>
    public static Order Reservation(IReadOnlyList<(StockItem Item, int Count, int PieceKr)> picks, string customer, string name, string contact, int kr, DateTime now)
    {
        var lines = picks.SelectMany(p => Enumerable.Range(0, Math.Max(1, p.Count)).Select(_ => new OrderLine
        {
            ItemId = p.Item.Id, Line = p.Item.Line, Kind = p.Item.Kind, Usage = p.Item.Usage, ListKr = p.PieceKr, Kr = p.PieceKr,
            Offer = p.Item.Deal,
        })).ToList();
        if (lines.Count == 0) throw new InvalidOperationException("Pakken er tom.");
        var first = lines[0].Line;
        var count = lines.Count;
        contact = contact.Trim();
        return new Order
        {
            ItemId = lines[0].ItemId,
            Line = count == 1 ? first : $"{first} + {count - 1} {(count == 2 ? "anden" : "andre")}",
            Kr = kr > 0 ? kr : lines.Sum(l => l.Kr),
            Channel = SaleChannels.Reservation, Delivery = "Afhentning",
            Customer = customer, Name = name.Trim(), Email = contact.Contains('@') ? contact : "", Phone = contact.Contains('@') ? "" : contact,
            CreatedAt = now, ExpiresAt = now + HoldFor,
            Lines = lines,
        };
    }

    public bool IsReservation => Channel == SaleChannels.Reservation;

    /// <summary>A held pack that is still held.</summary>
    public bool Holds(DateTime utcNow) => IsReservation && Reserves(utcNow);

    /// <summary>Solgt: the customer got the pack and paid (cash or transfer) - Kr = what was paid (0 = the pack price).
    /// Done at once, and Lager is told like for any paid order.</summary>
    public void SellReserved(int kr, DateTime now)
    {
        if (!IsReservation || Status != OrderStatuses.Pending) throw new InvalidOperationException($"Reservationen kan ikke sælges - den er {Status.ToLowerInvariant()}.");
        Status = OrderStatuses.PickedUp;
        PaidAt = PackedAt = DoneAt = now;
        PaidKr = kr > 0 ? kr : Kr;
    }

    public const int MaxMeeting = 200;

    /// <summary>The copies still in the pile (a thing taken out keeps its line, marked - nothing is hidden).</summary>
    public IEnumerable<OrderLine> Held => Lines.Where(l => l.RemovedAt is null);

    private void MustBeOpen()
    {
        if (!IsReservation || Status != OrderStatuses.Pending)
            throw new InvalidOperationException($"Bunken kan ikke ændres – den er {Status.ToLowerInvariant()}.");
    }

    /// <summary>A thing taken out of the pile (all its copies): back in the shop at once, the price counted again with the pack rules
    /// of the day it was ordered. The last thing out = the pile is gone (Annulleret). Returns the line's name.</summary>
    public string RemoveItem(int itemId, DateTime now)
    {
        MustBeOpen();
        var lines = Held.Where(l => l.ItemId == itemId).ToList();
        if (lines.Count == 0) throw new InvalidOperationException("Den er ikke i bunken.");
        foreach (var l in lines) l.RemovedAt = now;
        Reprice();
        if (!Held.Any()) Status = OrderStatuses.Cancelled;
        return lines[0].Line;
    }

    /// <summary>The pile's price: per pack kind its pack price for the pieces left; things outside a pack at their own price.</summary>
    public void Reprice()
    {
        var day = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc), Dk);
        Kr = Held.GroupBy(l => l.Offer).Sum(g => ITMartinVarer.Contracts.ShopDeals.Named(g.Key) is { EveryPrice: true } deal
            ? ITMartinVarer.Contracts.PackPricing.Kr(deal, g.Count(), day) : g.Sum(l => l.Kr));
        var held = Held.ToList();
        if (held.Count > 0) Line = held.Count == 1 ? held[0].Line : $"{held[0].Line} + {held.Count - 1} {(held.Count == 2 ? "anden" : "andre")}";
    }

    private static readonly TimeZoneInfo Dk = TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");

    /// <summary>Martin writes where and when ("Hos mig, Skelagervej 222 · torsdag kl. 16"); the customer is asked again.</summary>
    public void SetMeeting(string? text)
    {
        MustBeOpen();
        var t = (text ?? "").Trim();
        if (t.Length == 0) throw new InvalidOperationException("Skriv hvor og hvornår.");
        Meeting = t.Length > MaxMeeting ? t[..MaxMeeting] : t;
        MeetingOk = false;
    }

    /// <summary>The customer's "Det passer".</summary>
    public void ConfirmMeeting()
    {
        MustBeOpen();
        if (Meeting == "") throw new InvalidOperationException("Der er ikke aftalt et sted endnu.");
        MeetingOk = true;
    }

    /// <summary>Frigiv: the customer did not want it after all - the copies are back in the shop at once.</summary>
    public void Release()
    {
        if (!IsReservation || Status != OrderStatuses.Pending) throw new InvalidOperationException($"Reservationen kan ikke frigives - den er {Status.ToLowerInvariant()}.");
        Status = OrderStatuses.Cancelled;
    }

    /// <summary>A sale not tied to a thing in Lager (FreeAtMarket).</summary>
    public bool Free => ItemId == 0;

    /// <summary>Paid: the buyer's details are kept. The copies leave the stock when Lager books Sale().</summary>
    public void Pay(PaymentState s, DateTime utcNow)
    {
        if (Paid) return;
        Status = OrderStatuses.Paid;
        PaidAt = utcNow;
        PaidKr = s.PaidKr;
        (Email, Name, Phone, Address, Delivery) = (s.Email, s.Name, s.Phone, s.Address, s.Delivery);
    }

    /// <summary>What Lager is told when it is paid: one copy per line, with what the item's note should say.</summary>
    public StockSale Sale() => new(Token, Name != "" ? Name : Email,
        Held.Select(l => new StockSaleLine(l.ItemId, l.Kr, Channel switch
        {
            SaleChannels.Market => $"på loppemarkedet for {l.Kr} kr (salg {Id})",
            SaleChannels.Reservation => $"i en pakke for {l.Kr} kr stk. (reservation {Id}{(l.Offer != "" ? ", " + l.Offer : "")})",
            _ => $"i butikken for {l.Kr} kr (ordre {Id}{(l.Offer != "" ? ", " + l.Offer : "")})",
        })).ToList());

    /// <summary>Paid and Lager does not know yet.</summary>
    public bool NeedsBooking => Paid && !StockBooked;

    public void Expire()
    {
        if (Status == OrderStatuses.Pending) Status = OrderStatuses.Expired;
    }

    public void Pack(DateTime now)
    {
        if (Status != OrderStatuses.Paid) throw new InvalidOperationException($"Ordren kan ikke pakkes - den er {Status.ToLowerInvariant()}.");
        Status = OrderStatuses.Packed;
        PackedAt = now;
    }

    /// <summary>Sent with the post (from Betalt or Pakket - a small thing goes straight in the envelope).</summary>
    public void Send(string tracking, DateTime now)
    {
        if (Status is not (OrderStatuses.Paid or OrderStatuses.Packed)) throw new InvalidOperationException($"Ordren kan ikke sendes - den er {Status.ToLowerInvariant()}.");
        PackedAt ??= now;
        Status = OrderStatuses.Sent;
        Tracking = tracking.Trim();
        DoneAt = now;
    }

    public void PickUp(DateTime now)
    {
        if (Status is not (OrderStatuses.Paid or OrderStatuses.Packed)) throw new InvalidOperationException($"Ordren kan ikke afhentes - den er {Status.ToLowerInvariant()}.");
        PackedAt ??= now;
        Status = OrderStatuses.PickedUp;
        DoneAt = now;
    }

    /// <summary>A step back when a person pressed the wrong button: Sendt/Afhentet -> Pakket -> Betalt.</summary>
    public void Undo()
    {
        if (Status is OrderStatuses.Sent or OrderStatuses.PickedUp) { Status = OrderStatuses.Packed; DoneAt = null; Tracking = ""; }
        else if (Status == OrderStatuses.Packed) { Status = OrderStatuses.Paid; PackedAt = null; }
    }
}

/// <summary>One copy in a sale, at the price it was sold for and the offer that gave it.</summary>
public sealed class OrderLine
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ItemId { get; set; }              // the item in Lager
    public string Line { get; set; } = "";
    public string Kind { get; set; } = "";
    /// <summary>Brugt or Ny when it was sold - for the bookkeeping: brugtmoms covers used goods, new goods carry ordinary moms.</summary>
    public string Usage { get; set; } = Usages.Used;
    public int ListKr { get; set; }              // the normal shop price
    public int Kr { get; set; }                  // what it was sold for
    public string Offer { get; set; } = "";      // "10 for 800 kr", "50 % på bøger" or ""
    /// <summary>Taken out of a pile (2026-12-01) - kept so both sides can see what happened; not reserved, not sold.</summary>
    public DateTime? RemovedAt { get; set; }
}

/// <summary>What Stripe says about a checkout.</summary>
public sealed record PaymentState(bool Paid, bool Expired, int PaidKr = 0, string Email = "", string Name = "", string Phone = "",
    string Address = "", string Delivery = "");
