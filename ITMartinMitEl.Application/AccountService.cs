using System.Collections.Concurrent;
using ITMartinMitEl.Domain;

namespace ITMartinMitEl.Application;

public sealed record AccountResult(bool Ok, string? Error = null, UserAccount? User = null)
{
    public static AccountResult Fail(string error) => new(false, error);
    public static AccountResult Success(UserAccount user) => new(true, null, user);
}

/// <summary>
/// Accounts, households and the logins in them. Everything anyone can do to an account goes through here,
/// so the rules (AccountRules, LoginThrottle) are asked in one place. Persistence is the IAccountRepository port.
/// </summary>
public sealed class AccountService(IAccountRepository repo, IPasswordHasher hasher, TimeProvider? clock = null)
{
    public const int MinPasswordLength = AccountRules.MinPasswordLength;
    public static string Normalise(string? email) => AccountRules.Normalise(email);

    // Wrong passwords per mail, in memory (singleton service). A restart forgets them - fine for slowing down guessing.
    private readonly ConcurrentDictionary<string, List<DateTime>> _failures = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>Creates an account and the household that belongs to it.</summary>
    public async Task<AccountResult> RegisterAsync(string email, string password, string displayName, string? householdName = null)
    {
        if (AccountRules.NewLoginProblem(email, password) is { } problem) return AccountResult.Fail(problem);
        email = Normalise(email);
        if (await repo.EmailTakenAsync(email)) return AccountResult.Fail("Der findes allerede en bruger med den mail.");

        var household = new Household { Name = AccountRules.HouseholdName(householdName) };
        var user = NewLogin(email, password, displayName, UserRoles.Owner, household.Id);
        await repo.AddAsync(user, household);
        return AccountResult.Success(user);
    }

    /// <summary>An advisor has no household of their own - only the grants customers give them.</summary>
    public async Task<AccountResult> RegisterAdvisorAsync(string email, string password, string displayName)
    {
        if (AccountRules.NewLoginProblem(email, password) is { } problem) return AccountResult.Fail(problem);
        email = Normalise(email);
        if (await repo.EmailTakenAsync(email)) return AccountResult.Fail("Der findes allerede en bruger med den mail.");

        var user = NewLogin(email, password, displayName, UserRoles.Advisor, null);
        await repo.AddAsync(user);
        return AccountResult.Success(user);
    }

    public async Task<AccountResult> AuthenticateAsync(string email, string password)
    {
        var key = Normalise(email);
        var now = Now;
        var misses = _failures.GetOrAdd(key, _ => []);
        lock (misses)
        {
            if (LoginThrottle.IsBlocked(misses, now))
                return AccountResult.Fail($"For mange forkerte forsøg. Prøv igen om {LoginThrottle.MinutesLeft(misses, now)} min.");
        }

        var user = await repo.FindByEmailAsync(key);
        // The same answer either way, so the page never reveals whether a mail exists.
        if (user is null || !hasher.Verify(password ?? "", user.PasswordHash))
        {
            lock (misses)
            {
                misses.Add(now);
                misses.RemoveAll(t => now - t >= LoginThrottle.Window);
            }
            return AccountResult.Fail("Forkert mail eller adgangskode.");
        }

        lock (misses) misses.Clear();
        user.LastLoginUtc = now;
        await repo.SaveAsync(user);
        return AccountResult.Success(user);
    }

    /// <summary>True while this mail has had too many wrong passwords (the login page says so instead of "forkert").</summary>
    public bool IsThrottled(string email) =>
        _failures.TryGetValue(Normalise(email), out var misses) && LoginThrottle.IsBlocked(misses.ToArray(), Now);

    public async Task<AccountResult> ChangePasswordAsync(Guid userId, string current, string replacement)
    {
        if (AccountRules.PasswordProblem(replacement) is { } problem) return AccountResult.Fail(problem);
        var user = await repo.FindAsync(userId);
        if (user is null) return AccountResult.Fail("Brugeren findes ikke.");
        if (!hasher.Verify(current ?? "", user.PasswordHash)) return AccountResult.Fail("Den nuværende adgangskode passer ikke.");

        user.PasswordHash = hasher.Hash(replacement);
        await repo.SaveAsync(user);
        return AccountResult.Success(user);
    }

    /// <summary>Martin's admin page: a password reset by hand (the customer can also use "Glemt adgangskoden?").</summary>
    public async Task<AccountResult> ResetPasswordAsync(string email, string replacement)
    {
        if (AccountRules.PasswordProblem(replacement) is { } problem) return AccountResult.Fail(problem);
        var user = await repo.FindByEmailAsync(Normalise(email));
        if (user is null) return AccountResult.Fail("Brugeren findes ikke.");

        user.PasswordHash = hasher.Hash(replacement);
        await repo.SaveAsync(user);
        return AccountResult.Success(user);
    }

    /// <summary>
    /// GDPR delete. The last person in a household takes the household with it: settings, meter token, run log,
    /// consumption, reset tickets and every advisor grant. While others still share the household only this login goes.
    /// An advisor leaving revokes their own grants, never the customers' data. True when the household itself was deleted.
    /// </summary>
    public async Task<bool> DeleteAccountAsync(Guid userId)
    {
        var user = await repo.FindAsync(userId);
        if (user is null) return false;

        if (user.HouseholdId is { } householdId)
        {
            var othersStay = (await repo.MembersAsync(householdId)).Any(u => u.Id != userId);
            await repo.DeleteAsync(userId, othersStay ? null : householdId, revokeAsAdvisor: false, Now);
            return !othersStay;
        }

        await repo.DeleteAsync(userId, null, revokeAsAdvisor: true, Now);
        return true;
    }

    /// <summary>
    /// Adds another login to an existing household (a partner, a grown-up child) - same meter, same machines.
    /// A temporary password is made here and shown once.
    /// </summary>
    public async Task<(AccountResult Result, string? Password)> AddMemberAsync(Guid householdId, string email, string displayName)
    {
        var password = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(9))
            .Replace('+', 'x').Replace('/', 'y');
        if (AccountRules.NewLoginProblem(email, password) is { } problem) return (AccountResult.Fail(problem), null);

        email = Normalise(email);
        if (await repo.EmailTakenAsync(email)) return (AccountResult.Fail("Der findes allerede en bruger med den mail."), null);
        if (!await repo.HouseholdExistsAsync(householdId)) return (AccountResult.Fail("Hjemmet findes ikke."), null);

        var user = NewLogin(email, password, displayName, UserRoles.Owner, householdId);
        await repo.AddAsync(user);
        return (AccountResult.Success(user), password);
    }

    public Task<List<UserAccount>> MembersAsync(Guid householdId) => repo.MembersAsync(householdId);

    /// <summary>Takes another login out of the household. Never the one asking, never the household's data.</summary>
    public async Task<bool> RemoveMemberAsync(Guid householdId, Guid memberId, Guid askingUserId)
    {
        if (memberId == askingUserId) return false;
        var member = await repo.FindAsync(memberId);
        if (member is null || member.HouseholdId != householdId) return false;
        await repo.DeleteAsync(memberId, null, revokeAsAdvisor: false, Now);
        return true;
    }

    public Task<UserAccount?> FindAsync(Guid userId) => repo.FindAsync(userId);

    public Task<UserAccount?> FindByEmailAsync(string email) => repo.FindByEmailAsync(Normalise(email));

    public Task<List<UserAccount>> AllUsersAsync() => repo.AllUsersAsync();

    private UserAccount NewLogin(string email, string password, string displayName, string role, Guid? householdId) => new()
    {
        Email = email,
        PasswordHash = hasher.Hash(password),
        Role = role,
        HouseholdId = householdId,
        DisplayName = AccountRules.DisplayName(displayName, email),
    };
}
