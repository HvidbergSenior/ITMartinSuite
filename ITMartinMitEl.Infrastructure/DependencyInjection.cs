using ITMartinMitEl.Application;
using Microsoft.EntityFrameworkCore;

namespace ITMartinMitEl.Infrastructure;

public static class DependencyInjection
{
    /// <summary>MinElpris' database, accounts, advisor grants and per-household stores. The Server adds the per-request
    /// household (TenantContext) on top.</summary>
    public static IServiceCollection AddMitElInfrastructure(this IServiceCollection services, string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        services.AddDbContextFactory<MitElDbContext>(o => o.UseSqlite($"Data Source={dbPath}"));
        services.AddSingleton<IAccountRepository, EfAccounts>();
        services.AddSingleton<IAdvisorGrants, EfAdvisorGrants>();
        services.AddSingleton<IPasswordHasher, Pbkdf2Hasher>();
        services.AddSingleton<HouseholdRegistry>();
        services.AddSingleton<IHouseholds>(sp => sp.GetRequiredService<HouseholdRegistry>());
        services.AddSingleton<AccountService>();
        services.AddSingleton<AdvisorService>();
        services.AddScoped<CustomerSetupReader>();
        services.AddSingleton<PhotoReader>();                       // camera-only setup + start (2026-09-27)
        services.AddSingleton<IPhotoBatchReader>(sp => sp.GetRequiredService<PhotoReader>());
        services.AddSingleton<SetupUseCases>();                     // first-time setup /kom-i-gang (2026-12-01)
        return services;
    }
}
