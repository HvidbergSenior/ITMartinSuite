using ITMartinLager.Application;

namespace ITMartinLager.Server;

/// <summary>"Tjek med omslaget" runs in the background (minutes for a hundred things) - one run at a time; the front page shows how far.</summary>
public sealed class CoverIdentifyRunner(IServiceScopeFactory scopes, ILogger<CoverIdentifyRunner> log)
{
    private int _running;
    public CoverIdentifyUseCases.Run? Last { get; private set; }
    public string? Kind { get; private set; }
    public bool Running => _running == 1;

    public bool Start(string? kind)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return false;
        Kind = kind;
        Last = new(0, 0, 0, 0);
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopes.CreateScope();
                var uc = scope.ServiceProvider.GetRequiredService<CoverIdentifyUseCases>();
                Last = await uc.RunAsync(CoverIdentifyUseCases.MaxPerRun, kind, new Progress<CoverIdentifyUseCases.Run>(r => Last = r));
                log.LogInformation("Cover identify {Kind}: {Run}", kind ?? "alle", Last);
            }
            catch (Exception ex) { log.LogWarning(ex, "Cover identify stopped"); }
            finally { Interlocked.Exchange(ref _running, 0); }
        });
        return true;
    }
}
