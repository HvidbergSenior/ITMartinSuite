using System.Security.Cryptography;
using ITMartinMitEl.Domain;

namespace ITMartinMitEl.Application;

public sealed record AdvisorCustomer(Guid HouseholdId, string HouseholdName, string OwnerEmail, DateTime GrantedUtc, DateTime ExpiresUtc);

public sealed record GrantView(Guid Id, string Code, string AdvisorName, DateTime CreatedUtc, DateTime ExpiresUtc, DateTime? RedeemedUtc, DateTime? RevokedUtc)
{
    public bool IsWaiting => RedeemedUtc is null && RevokedUtc is null;
}

/// <summary>
/// The bridge between a customer and Martin: the customer makes a code, the advisor redeems it once, and the customer
/// can take it back whenever they like. An advisor never reaches a household any other way.
/// </summary>
public sealed class AdvisorService(IAdvisorGrants grants, IAccountRepository accounts, TimeProvider? clock = null)
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>A fresh code for the customer to hand over. Readable over the phone.</summary>
    public async Task<string> CreateCodeAsync(Guid householdId)
    {
        string code;
        do { code = AdvisorCodes.New(RandomNumberGenerator.GetInt32); }
        while (await grants.CodeExistsAsync(code));

        await grants.AddAsync(new AdvisorAccess
        {
            HouseholdId = householdId,
            Code = code,
            CreatedAtUtc = Now,
            ExpiresUtc = Now.Add(AdvisorCodes.CodeLifetime),
        });
        return code;
    }

    public async Task<(bool Ok, string Message)> RedeemAsync(string code, Guid advisorUserId)
    {
        var grant = await grants.FindByCodeAsync(AdvisorCodes.Normalise(code));
        if (AdvisorCodes.RedeemProblem(grant, Now) is { } problem) return (false, problem);

        grant!.AdvisorUserId = advisorUserId;
        grant.RedeemedUtc = Now;
        grant.ExpiresUtc = Now.Add(AdvisorCodes.GrantLifetime);
        await grants.SaveAsync(grant);
        return (true, "Adgang oprettet.");
    }

    /// <summary>The customer taking their data back. Works on a used code and an unused one alike.</summary>
    public async Task<bool> RevokeAsync(Guid householdId, Guid grantId)
    {
        var grant = await grants.FindAsync(householdId, grantId);
        if (grant is null) return false;
        grant.RevokedUtc = Now;
        await grants.SaveAsync(grant);
        return true;
    }

    /// <summary>The single question every advisor page must ask before showing anything.</summary>
    public async Task<bool> HasAccessAsync(Guid advisorUserId, Guid householdId) =>
        (await grants.BetweenAsync(advisorUserId, householdId)).Any(g => g.IsActive(Now));

    /// <summary>Synchronous twin of <see cref="HasAccessAsync"/>, for resolving the store during DI.</summary>
    public bool HasAccess(Guid advisorUserId, Guid householdId) =>
        grants.Between(advisorUserId, householdId).Any(g => g.IsActive(Now));

    public async Task<List<AdvisorCustomer>> CustomersAsync(Guid advisorUserId)
    {
        var now = Now;
        var result = new List<AdvisorCustomer>();
        foreach (var grant in (await grants.ForAdvisorAsync(advisorUserId)).Where(g => g.IsActive(now)))
        {
            var name = await accounts.HouseholdNameAsync(grant.HouseholdId);
            if (name is null) continue;
            var owner = (await accounts.MembersAsync(grant.HouseholdId)).FirstOrDefault();
            result.Add(new AdvisorCustomer(grant.HouseholdId, name, owner?.Email ?? "(ukendt)",
                grant.RedeemedUtc ?? grant.CreatedAtUtc, grant.ExpiresUtc));
        }
        return result.OrderBy(c => c.HouseholdName).ToList();
    }

    /// <summary>What the customer sees on their own page: who has access, and codes not yet used.</summary>
    public async Task<List<GrantView>> GrantsForHouseholdAsync(Guid householdId)
    {
        var views = new List<GrantView>();
        foreach (var grant in (await grants.ForHouseholdAsync(householdId)).OrderByDescending(a => a.CreatedAtUtc))
        {
            var advisor = grant.AdvisorUserId is { } id ? await accounts.FindAsync(id) : null;
            views.Add(new GrantView(grant.Id, grant.Code,
                advisor?.DisplayName ?? advisor?.Email ?? "(ikke brugt endnu)",
                grant.CreatedAtUtc, grant.ExpiresUtc, grant.RedeemedUtc, grant.RevokedUtc));
        }
        return views;
    }

    /// <summary>"ABCD-EFGH" - only for showing; the stored code has no dash.</summary>
    public static string Pretty(string code) => AdvisorCodes.Pretty(code);
}
