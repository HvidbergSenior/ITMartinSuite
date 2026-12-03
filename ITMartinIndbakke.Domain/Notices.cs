namespace ITMartinIndbakke.Domain;

/// <summary>
/// "Set og slet" (user 2026-12-03: "there are lots like these that just needs to be seen and then deleted").
/// A notice = a mail whose whole message is its subject line: "Bertil har fået ny post fra Salling Group", login codes,
/// "din tid hos tandlægen", app notices. The secretary shows each one ONCE in the morning round, then it goes to Papirkurv.
/// The rules, in one place:
/// - only Digital Post notices and Notifikationer - never people, Haster, receipts or starred mail;
/// - a Digital Post notice waits 7 days (time to open the letter in e-Boks / mit.dk - the letter itself is never touched);
/// - senders the caller protects (live cases in Husk) stay;
/// - delete = Gmail's Papirkurv (30 days) with Fortryd, like every other clean-up.
/// </summary>
public static class NoticeRules
{
    public static readonly TimeSpan DigitalPostWait = TimeSpan.FromDays(7);

    public static bool IsNotice(MailHeader m, MailCategory c) =>
        !m.Flagged && c is MailCategory.DigitalPost or MailCategory.Notifikationer;

    /// <summary>May it go to Papirkurv now? (shown once is the caller's part)</summary>
    public static bool CanTrash(MailHeader m, MailCategory c, DateTimeOffset now, IReadOnlyCollection<string> protectedSenders) =>
        IsNotice(m, c)
        && !IsProtected(m, protectedSenders)
        && (c != MailCategory.DigitalPost || now - m.Date >= DigitalPostWait);

    /// <summary>Protected = the whole address, or its domain (also a sub-domain: "easypark.net" covers "hello.easypark.net").</summary>
    public static bool IsProtected(MailHeader m, IReadOnlyCollection<string> protectedSenders) =>
        protectedSenders.Any(p =>
        {
            var x = p.Trim().TrimStart('@').ToLowerInvariant();
            if (x.Length == 0) return false;
            return x.Contains('@')
                ? string.Equals(m.FromAddress, x, StringComparison.OrdinalIgnoreCase)
                : m.Domain == x || m.Domain.EndsWith("." + x, StringComparison.Ordinal);
        });

    /// <summary>The one line the secretary shows: who + the subject (which IS the message). Never the mail text.</summary>
    public static string Line(MailHeader m) =>
        (string.IsNullOrWhiteSpace(m.FromName) ? m.FromAddress : m.FromName.Trim()) + ": " + m.Subject.Trim();
}
