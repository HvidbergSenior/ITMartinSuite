namespace ITMartinMitEl.Domain;

/// <summary>What a login must look like. One place, so sign-up, change, reset and "flere i husstanden" ask the same.</summary>
public static class AccountRules
{
    public const int MinPasswordLength = 8;

    /// <summary>The mail is the login name: stored trimmed and lowercase.</summary>
    public static string Normalise(string? email) => (email ?? "").Trim().ToLowerInvariant();

    public static bool LooksLikeEmail(string email) =>
        email.Length >= 5 && email.Contains('@') && email.IndexOf('.', email.IndexOf('@')) > 0;

    /// <summary>Null when fine, else the Danish sentence the page shows.</summary>
    public static string? PasswordProblem(string? password) =>
        (password ?? "").Length < MinPasswordLength ? $"Adgangskoden skal være mindst {MinPasswordLength} tegn." : null;

    /// <summary>Null when the pair can make a new login, else the sentence to show.</summary>
    public static string? NewLoginProblem(string? email, string? password) =>
        !LooksLikeEmail(Normalise(email)) ? "Skriv en rigtig mailadresse." : PasswordProblem(password);

    /// <summary>A display name, or the mail when none was typed.</summary>
    public static string DisplayName(string? typed, string email) =>
        string.IsNullOrWhiteSpace(typed) ? email : typed.Trim();

    public static string HouseholdName(string? typed) =>
        string.IsNullOrWhiteSpace(typed) ? "Mit hjem" : typed.Trim();
}

/// <summary>
/// Too many wrong passwords (2026-12-01, prod plan): after <see cref="MaxFailures"/> misses for the same mail within
/// <see cref="Window"/>, further tries are refused until the oldest miss is older than the window. Pure rule - the
/// Application keeps the times in memory (a restart forgets them, which is fine for slowing down guessing).
/// </summary>
public static class LoginThrottle
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(15);

    public static IReadOnlyList<DateTime> Recent(IEnumerable<DateTime> failuresUtc, DateTime nowUtc) =>
        failuresUtc.Where(t => nowUtc - t < Window).ToList();

    public static bool IsBlocked(IEnumerable<DateTime> failuresUtc, DateTime nowUtc) =>
        Recent(failuresUtc, nowUtc).Count >= MaxFailures;

    /// <summary>Whole minutes until the next try is allowed (at least 1), for the page text.</summary>
    public static int MinutesLeft(IEnumerable<DateTime> failuresUtc, DateTime nowUtc)
    {
        var recent = Recent(failuresUtc, nowUtc).OrderBy(t => t).ToList();
        if (recent.Count < MaxFailures) return 0;
        var freeAt = recent[recent.Count - MaxFailures] + Window;
        return Math.Max(1, (int)Math.Ceiling((freeAt - nowUtc).TotalMinutes));
    }
}

/// <summary>The customer's consent code for an advisor: 8 letters/digits, readable over the phone.</summary>
public static class AdvisorCodes
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no O/0, I/1: it gets read aloud
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromDays(30);
    public static readonly TimeSpan GrantLifetime = TimeSpan.FromDays(365);

    /// <summary>A new code from a random source (<paramref name="next"/> gives 0..n-1).</summary>
    public static string New(Func<int, int> next)
    {
        var chars = new char[8];
        for (var i = 0; i < chars.Length; i++) chars[i] = Alphabet[next(Alphabet.Length)];
        return new string(chars);
    }

    /// <summary>What the advisor typed -> the stored form ("abcd-efgh" -> "ABCDEFGH").</summary>
    public static string Normalise(string? typed) => (typed ?? "").Trim().ToUpperInvariant().Replace("-", "");

    /// <summary>"ABCD-EFGH" - only for showing; the stored code has no dash.</summary>
    public static string Pretty(string code) => code.Length == 8 ? $"{code[..4]}-{code[4..]}" : code;

    /// <summary>Null when the code may be redeemed now, else why not.</summary>
    public static string? RedeemProblem(AdvisorAccess? grant, DateTime nowUtc) =>
        grant is null ? "Koden findes ikke."
        : grant.RevokedUtc is not null ? "Koden er trukket tilbage af kunden."
        : grant.AdvisorUserId is not null ? "Koden er allerede brugt."
        : nowUtc >= grant.ExpiresUtc ? "Koden er udløbet. Bed kunden lave en ny."
        : null;
}
