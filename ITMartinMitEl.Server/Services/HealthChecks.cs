using ITMartinMitEl.Infrastructure;
using ITMartin.Shared.UI.Kolibri;
using ITMartinMitEl.Application;

namespace ITMartinMitEl.Server.Services;

/// <summary>
/// What /health checks besides "the app answers" (2026-12-01): the database answers, the data folder has room, and the
/// 6-hourly meter sync is still going round. Kontrol polls /health on the public url and pushes an alarm after 3 min of
/// 503 - MinElpris died unnoticed once (Exited 137, Oct 2026). One customer's bad Eloverblik token never fails it.
/// </summary>
public static class HealthChecks
{
    private static readonly DateTime Started = DateTime.UtcNow;
    public const long MinFreeBytes = 200L * 1024 * 1024;
    public static readonly TimeSpan SyncLate = TimeSpan.FromHours(13);   // two missed 6-hour rounds

    public static async Task<IReadOnlyList<KolibriHealthItem>> RunAsync(IServiceProvider sp)
    {
        var items = new List<KolibriHealthItem>();

        try
        {
            var users = await sp.GetRequiredService<IAccountRepository>().AllUsersAsync();
            items.Add(new("database", true, $"{users.Count} logins"));
        }
        catch (Exception ex) { items.Add(new("database", false, ex.GetType().Name)); }

        try
        {
            var dataDir = sp.GetRequiredService<IConfiguration>()["DataDir"] ?? "/data";
            var free = new DriveInfo(Path.GetFullPath(dataDir)).AvailableFreeSpace;
            items.Add(new("disk", free >= MinFreeBytes, $"{free / 1024 / 1024} MB fri"));
        }
        catch (Exception ex) { items.Add(new("disk", true, "ukendt: " + ex.GetType().Name)); }

        var sync = sp.GetRequiredService<ConsumptionSync>();
        items.Add(SyncItem(sync.LastRoundUtc, Started, DateTime.UtcNow));
        return items;
    }

    /// <summary>Fails only when the sync loop has been silent for over 13 h - both since start and since its last round.</summary>
    public static KolibriHealthItem SyncItem(DateTime? lastRoundUtc, DateTime startedUtc, DateTime nowUtc)
    {
        var since = lastRoundUtc ?? startedUtc;
        var ok = nowUtc - since < SyncLate;
        return new("elmåler-sync", ok, lastRoundUtc is null ? "ikke kørt endnu siden start" : $"sidst {lastRoundUtc:yyyy-MM-dd HH:mm} UTC");
    }
}
