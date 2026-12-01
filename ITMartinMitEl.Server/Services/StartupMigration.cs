using ITMartinMitEl.Server.Data;
using Microsoft.EntityFrameworkCore;

namespace ITMartinMitEl.Server.Services;

/// <summary>
/// On every start: makes sure the tables exist and Martin's advisor account is there if it is configured.
/// (The 2026-10 import of the old single-household household.json was removed 2026-12-01 - every live household is in the database.)
/// </summary>
public static class StartupMigration
{
    public static void Run(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        var factory = services.GetRequiredService<IDbContextFactory<MitElDbContext>>();
        using var db = factory.CreateDbContext();
        MitElSchema.Ensure(db);

        EnsureAdvisor(db, config, logger);
    }

    private static void EnsureAdvisor(MitElDbContext db, IConfiguration config, ILogger logger)
    {
        var email = AccountService.Normalise(config["MitEl:AdvisorEmail"] ?? "");
        var password = config["MitEl:AdvisorPassword"] ?? "";
        if (email.Length == 0 || password.Length < AccountService.MinPasswordLength) return;
        if (db.Users.Any(u => u.Email == email)) return;

        db.Users.Add(new UserAccount
        {
            Email = email,
            PasswordHash = PasswordHasher.Hash(password),
            Role = UserRoles.Advisor,
            HouseholdId = null,
            DisplayName = config["MitEl:AdvisorName"] ?? "ITMartin",
        });
        db.SaveChanges();
        logger.LogInformation("KOLIBRI-MITEL: advisor account {Email} created", email);
    }
}
