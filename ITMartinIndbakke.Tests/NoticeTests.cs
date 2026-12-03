using FluentAssertions;
using ITMartinIndbakke.Domain;

namespace ITMartinIndbakke.Tests;

public class NoticeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private static MailHeader Mail(string from = "besked@advisering.e-boks.dk", string name = "e-Boks",
        string subject = "Bertil Hvidberg har fået ny post fra Salling Group", int daysAgo = 0) =>
        new(1, "id", from, name, subject, Now.AddDays(-daysAgo), false, false, true, null, false, false, true, GmailTab.Updates);

    [Test]
    public void Only_digital_post_and_notifications_are_notices_never_starred()
    {
        NoticeRules.IsNotice(Mail(), MailCategory.DigitalPost).Should().BeTrue();
        NoticeRules.IsNotice(Mail(), MailCategory.Notifikationer).Should().BeTrue();
        NoticeRules.IsNotice(Mail() with { Flagged = true }, MailCategory.Notifikationer).Should().BeFalse();
        foreach (var keep in new[] { MailCategory.Haster, MailCategory.SkalSvares, MailCategory.Kvitteringer, MailCategory.Reklame, MailCategory.Nyhedsbreve, MailCategory.Andet })
            NoticeRules.IsNotice(Mail(), keep).Should().BeFalse(keep.ToString());
    }

    [Test]
    public void Digital_post_notice_waits_7_days_so_the_letter_can_be_opened()
    {
        NoticeRules.CanTrash(Mail(daysAgo: 6), MailCategory.DigitalPost, Now, []).Should().BeFalse();
        NoticeRules.CanTrash(Mail(daysAgo: 7), MailCategory.DigitalPost, Now, []).Should().BeTrue();
        NoticeRules.CanTrash(Mail(from: "noreply@danlon.dk", daysAgo: 0), MailCategory.Notifikationer, Now, []).Should().BeTrue();
    }

    [Test]
    public void Protected_senders_stay_by_address_domain_or_sub_domain()
    {
        var easypark = Mail(from: "dpo@hello.easypark.net");
        NoticeRules.IsProtected(easypark, ["easypark.net"]).Should().BeTrue();
        NoticeRules.IsProtected(easypark, ["@easypark.net"]).Should().BeTrue();
        NoticeRules.IsProtected(easypark, ["DPO@hello.easypark.net"]).Should().BeTrue();
        NoticeRules.IsProtected(easypark, ["park.net", "other@hello.easypark.net", " "]).Should().BeFalse();
        NoticeRules.CanTrash(easypark, MailCategory.Notifikationer, Now, ["easypark.net"]).Should().BeFalse();
    }

    [Test]
    public void Line_is_sender_and_subject_only()
    {
        NoticeRules.Line(Mail()).Should().Be("e-Boks: Bertil Hvidberg har fået ny post fra Salling Group");
        NoticeRules.Line(Mail(name: " ", from: "noreply@danlon.dk", subject: "Ny lønseddel ")).Should().Be("noreply@danlon.dk: Ny lønseddel");
    }
}
