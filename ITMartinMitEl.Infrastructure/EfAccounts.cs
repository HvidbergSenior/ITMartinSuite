using ITMartinMitEl.Application;
using ITMartinMitEl.Domain;
using Microsoft.EntityFrameworkCore;

namespace ITMartinMitEl.Infrastructure;

/// <summary>IAccountRepository on mitel.db. A context per call, like the rest of the app.</summary>
public sealed class EfAccounts(IDbContextFactory<MitElDbContext> factory) : IAccountRepository
{
    public async Task<UserAccount?> FindAsync(Guid userId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
    }

    public async Task<UserAccount?> FindByEmailAsync(string normalisedEmail)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Email == normalisedEmail);
    }

    public async Task<bool> EmailTakenAsync(string normalisedEmail)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AnyAsync(u => u.Email == normalisedEmail);
    }

    public async Task<bool> HouseholdExistsAsync(Guid householdId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Households.AnyAsync(h => h.Id == householdId);
    }

    public async Task<string?> HouseholdNameAsync(Guid householdId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Households.Where(h => h.Id == householdId).Select(h => h.Name).FirstOrDefaultAsync();
    }

    public async Task AddAsync(UserAccount user, Household? newHousehold = null)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (newHousehold is not null) db.Households.Add(newHousehold);
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    public async Task SaveAsync(UserAccount user)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Users.Update(user);
        await db.SaveChangesAsync();
    }

    public async Task<List<UserAccount>> MembersAsync(Guid householdId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().Where(u => u.HouseholdId == householdId).OrderBy(u => u.CreatedAtUtc).ToListAsync();
    }

    public async Task<List<UserAccount>> AllUsersAsync()
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync();
    }

    public async Task DeleteAsync(Guid userId, Guid? householdToDelete, bool revokeAsAdvisor, DateTime nowUtc)
    {
        await using var db = await factory.CreateDbContextAsync();
        var user = await db.Users.FindAsync(userId);
        if (user is null) return;

        db.PasswordResets.RemoveRange(await db.PasswordResets.Where(r => r.UserId == userId).ToListAsync());

        if (householdToDelete is { } householdId)
        {
            if (await db.Households.FindAsync(householdId) is { } household) db.Households.Remove(household);
            db.AdvisorAccess.RemoveRange(await db.AdvisorAccess.Where(a => a.HouseholdId == householdId).ToListAsync());
        }
        if (revokeAsAdvisor)
            foreach (var grant in await db.AdvisorAccess.Where(a => a.AdvisorUserId == userId).ToListAsync())
                grant.RevokedUtc ??= nowUtc;

        db.Users.Remove(user);
        await db.SaveChangesAsync();
    }
}

/// <summary>IAdvisorGrants on mitel.db.</summary>
public sealed class EfAdvisorGrants(IDbContextFactory<MitElDbContext> factory) : IAdvisorGrants
{
    public async Task<bool> CodeExistsAsync(string code)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AnyAsync(a => a.Code == code);
    }

    public async Task AddAsync(AdvisorAccess grant)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.AdvisorAccess.Add(grant);
        await db.SaveChangesAsync();
    }

    public async Task<AdvisorAccess?> FindByCodeAsync(string code)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AsNoTracking().FirstOrDefaultAsync(a => a.Code == code);
    }

    public async Task<AdvisorAccess?> FindAsync(Guid householdId, Guid grantId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AsNoTracking().FirstOrDefaultAsync(a => a.Id == grantId && a.HouseholdId == householdId);
    }

    public async Task SaveAsync(AdvisorAccess grant)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.AdvisorAccess.Update(grant);
        await db.SaveChangesAsync();
    }

    public async Task<List<AdvisorAccess>> ForAdvisorAsync(Guid advisorUserId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AsNoTracking().Where(a => a.AdvisorUserId == advisorUserId).ToListAsync();
    }

    public async Task<List<AdvisorAccess>> ForHouseholdAsync(Guid householdId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AsNoTracking().Where(a => a.HouseholdId == householdId).ToListAsync();
    }

    public async Task<List<AdvisorAccess>> BetweenAsync(Guid advisorUserId, Guid householdId)
    {
        await using var db = await factory.CreateDbContextAsync();
        return await db.AdvisorAccess.AsNoTracking()
            .Where(a => a.AdvisorUserId == advisorUserId && a.HouseholdId == householdId).ToListAsync();
    }

    public List<AdvisorAccess> Between(Guid advisorUserId, Guid householdId)
    {
        using var db = factory.CreateDbContext();
        return db.AdvisorAccess.AsNoTracking()
            .Where(a => a.AdvisorUserId == advisorUserId && a.HouseholdId == householdId).ToList();
    }
}

/// <summary>The IPasswordHasher port on the PBKDF2 hasher.</summary>
public sealed class Pbkdf2Hasher : IPasswordHasher
{
    public string Hash(string password) => PasswordHasher.Hash(password);
    public bool Verify(string password, string stored) => PasswordHasher.Verify(password, stored);
}
