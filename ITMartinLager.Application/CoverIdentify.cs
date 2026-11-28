using ITMartinLager.Domain;

namespace ITMartinLager.Application;

/// <summary>Free catalogues with front covers (MusicBrainz/Cover Art Archive, TMDb, Open Library) - no AI.</summary>
public interface ICoverCandidates
{
    /// <summary>Up to a handful of candidates for what was read on this thing, each with a cover picture.</summary>
    Task<List<CoverCandidate>> FindAsync(Item item, CancellationToken ct);
}

/// <summary>
/// Ret varerne by the cover (2026-11-28): for each unsure thing of a catalogue kind, compare our photo with the catalogue covers
/// (OpenCV, as CoverMatchUseCases). Same cover = the right names and sure, so it leaves Ret varerne; none = a note that the reading
/// is probably wrong. Free, slow on purpose (the catalogues ask for about one call a second).
/// </summary>
public sealed class CoverIdentifyUseCases(IItemRepository items, IPhotoStore photos, ICoverMatcher matcher, ICoverCandidates catalogue)
{
    public sealed record Run(int Tried, int Confirmed, int NoMatch, int Left);

    public const int MaxPerRun = 500;

    public async Task<Run> RunAsync(int max, string? kind = null, IProgress<Run>? progress = null, CancellationToken ct = default)
    {
        var todo = (await items.ByIdsAsync(await items.UnsureIdsAsync(10_000, ct, kind), ct)).Where(CoverIdentity.Checkable).ToList();
        int tried = 0, confirmed = 0, none = 0;
        foreach (var item in todo.Take(Math.Clamp(max, 1, MaxPerRun)))
        {
            ct.ThrowIfCancellationRequested();
            if (await photos.ReadAsync(item.ItemPhoto, ct) is not { } ours) continue;
            var compared = new List<(CoverCandidate, int)>();
            foreach (var c in await catalogue.FindAsync(item, ct))
                if (await matcher.MatchAsync(ours, c.ImageUrl, ct) is { } points) compared.Add((c, points));
            tried++;
            if (CoverIdentity.Best(compared) is var (best, pts)) { CoverIdentity.Confirm(item, best, pts); confirmed++; }
            else { CoverIdentity.NoMatch(item); none++; }
            await items.UpdateAsync([item], ct);
            progress?.Report(new Run(tried, confirmed, none, Math.Max(0, todo.Count - tried)));
        }
        return new Run(tried, confirmed, none, Math.Max(0, todo.Count - tried));
    }
}
