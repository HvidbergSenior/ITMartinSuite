using ITMartinMitEl.Domain;

namespace ITMartinMitEl.Application;

/// <summary>Logins and households in MinElpris' own database (mitel.db). Only reads and writes - the rules are in the use cases.</summary>
public interface IAccountRepository
{
    Task<UserAccount?> FindAsync(Guid userId);
    Task<UserAccount?> FindByEmailAsync(string normalisedEmail);
    Task<bool> EmailTakenAsync(string normalisedEmail);
    Task<bool> HouseholdExistsAsync(Guid householdId);
    Task<string?> HouseholdNameAsync(Guid householdId);

    /// <summary>Adds the login, and its new household when one is given - in one save.</summary>
    Task AddAsync(UserAccount user, Household? newHousehold = null);

    /// <summary>Writes the changed fields of an existing login (password, last login).</summary>
    Task SaveAsync(UserAccount user);

    Task<List<UserAccount>> MembersAsync(Guid householdId);
    Task<List<UserAccount>> AllUsersAsync();

    /// <summary>
    /// Removes the login and its reset tickets in one save. With <paramref name="householdToDelete"/> the household row
    /// (settings, meter token, consumption) and every grant to it go too; with <paramref name="revokeAsAdvisor"/> the
    /// advisor's own grants are marked revoked (the customers' data stays).
    /// </summary>
    Task DeleteAsync(Guid userId, Guid? householdToDelete, bool revokeAsAdvisor, DateTime nowUtc);
}

/// <summary>The customer -> advisor consent codes.</summary>
public interface IAdvisorGrants
{
    Task<bool> CodeExistsAsync(string code);
    Task AddAsync(AdvisorAccess grant);
    Task<AdvisorAccess?> FindByCodeAsync(string code);
    /// <summary>Only a grant of THIS household - a customer can never touch another customer's grant.</summary>
    Task<AdvisorAccess?> FindAsync(Guid householdId, Guid grantId);
    Task SaveAsync(AdvisorAccess grant);
    Task<List<AdvisorAccess>> ForAdvisorAsync(Guid advisorUserId);
    Task<List<AdvisorAccess>> ForHouseholdAsync(Guid householdId);
    Task<List<AdvisorAccess>> BetweenAsync(Guid advisorUserId, Guid householdId);
    /// <summary>Synchronous twin, used while the per-request household store is resolved.</summary>
    List<AdvisorAccess> Between(Guid advisorUserId, Guid householdId);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string stored);
}

/// <summary>One household's json data, by id (the advisor's checklist reads customers this way).</summary>
public interface IHouseholds
{
    HouseholdData Data(Guid householdId);
    void Update(Guid householdId, Action<HouseholdData> change);
    DateOnly? ConsumptionUntil(Guid householdId);
}
