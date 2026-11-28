using ITMartinLager.Domain;

namespace ITMartinLager.Application;

/// <summary>Taking things into stock. What they ARE is found out in Vareinfo (photo of a pile, barcodes) - Lager gets
/// the result through the intake (IntakeUseCases) and from the Bøger page. No box needed (user 2026-10-12: choosing
/// a box is "way to difficult") - a box is only an optional "where is it".</summary>
public sealed class RegistrationUseCases(IItemRepository items)
{
    /// <summary>Same thing in the same condition = one row (in the box, when one is given; anywhere in stock otherwise).
    /// In a box the amount is the most seen in ONE photo - another photo of the same thing is the same copy (user 2026-10-24).
    /// Vareinfo only sends a thing we already have when the person said "+1 eksemplar".</summary>
    /// <param name="placed">When given: every saved thing that has no own photo yet, with what was read - so the caller
    /// can cut its picture out of the pile photo (Intake).</param>
    public async Task<(int Added, int Merged)> SaveAsync(int? boxId, int? photoId, IEnumerable<Found> found, CancellationToken ct = default,
        List<(Item Item, Found Found)>? placed = null, string? status = null, string? seller = null)
    {
        var list = found.ToList();
        var stock = boxId is { } b ? await items.InBoxAsync(b, ct) : await items.WithTitlesAsync(list.Select(f => f.Title).ToList(), ct);
        var added = new List<Item>();
        var merged = new List<Item>();
        // Already in the box before this photo, and how many of each this photo shows.
        var before = boxId is not null ? stock.ToHashSet() : [];
        var seenNow = new Dictionary<Item, int>();
        foreach (var f in list)
        {
            // In a box (user 2026-10-15: "if duplicate it should just add one. The amounts are not that important. It
            // is more the box number"): what looks like the same thing in the same box is one more copy, even when the
            // condition or a detail was read a little differently.
            var same = stock.FirstOrDefault(i => i.SameAs(f)) ?? (boxId is not null ? stock.FirstOrDefault(i => i.LooksLike(f)) : null);
            if (same is not null && same.ItemPhoto == "" && f.Area is not null) placed?.Add((same, f));
            if (same is not null)
            {
                if (before.Contains(same) && !LotCount.IsLot(same.Title))
                {
                    // User 2026-10-24 ("took pictures of the same item 3 times... it says increment"): in a box, seeing it
                    // again in another photo is the same copy. Only more copies in one photo than we have raise the amount.
                    seenNow[same] = seenNow.GetValueOrDefault(same) + f.Quantity;
                    if (seenNow[same] <= same.Quantity) continue;
                    same.Quantity = seenNow[same];
                }
                else same.Quantity += f.Quantity;   // two copies in the same photo
                same.Touch();
                if (!merged.Contains(same) && !added.Contains(same)) merged.Add(same);
                continue;
            }
            var item = Item.From(f, boxId, photoId);
            if (status is not null) item.Status = status;   // a Fund box's things are Fund, not ours yet
            if (!string.IsNullOrEmpty(seller)) item.Seller = seller;   // someone else's box: the small mark (Marianne, 2026-11-27)
            stock.Add(item);
            added.Add(item);
            if (f.Area is not null) placed?.Add((item, f));
        }
        await items.AddAsync(added, ct);
        await items.UpdateAsync(merged, ct);
        return (added.Count, list.Count - added.Count);
    }

    /// <summary>For each thing: how many we already have of what looks like the same thing (0 = new), and which item.</summary>
    public async Task<List<(int Quantity, int? ItemId)>> InStockAsync(IReadOnlyList<Found> found, CancellationToken ct = default)
    {
        var stock = await items.WithTitlesAsync(found.Select(f => f.Title).ToList(), ct, found.Select(f => f.Barcode).ToList());
        return found.Select(f => (stock.FirstOrDefault(i => i.SameAs(f)) ?? stock.FirstOrDefault(i => i.LooksLike(f))) is { } i
            ? (i.Quantity, (int?)i.Id) : (0, null)).ToList();
    }

    /// <summary>"+1 eksemplar" in Vareinfo: more copies of exactly the item it pointed at. Returns how many items changed.</summary>
    /// <summary>Quantity 0 = no copy added, only the barcode ("Samme – gem ikke" on a scanned row).</summary>
    public async Task<int> AddCopiesAsync(IReadOnlyList<(int ItemId, int Quantity, string Barcode)> copies, CancellationToken ct = default)
    {
        var changed = new List<Item>();
        foreach (var (id, qty, code) in copies)
        {
            if (await items.GetAsync(id, ct) is not { } item || item.Status == Statuses.Solgt) continue;
            var gotCode = item.GiveBarcode(code);
            if (qty > 0) { item.Quantity += qty; item.Touch(); }
            if (qty > 0 || gotCode) changed.Add(item);
        }
        await items.UpdateAsync(changed, ct);
        return changed.Count;
    }
}
