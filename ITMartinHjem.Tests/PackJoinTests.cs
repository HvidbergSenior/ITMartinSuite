using FluentAssertions;
using ITMartinHjem.Application;
using ITMartinHjem.Domain;

namespace ITMartinHjem.Tests;

// "Få dit nummer" in Din pakke (2026-12-01): a new customer is logged straight in, a known e-mail is not, and a bot is stopped.
public class PackJoinTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Test]
    public void One_address_may_sign_up_five_times_an_hour()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
        var t = new SignUpThrottle(clock);
        Enumerable.Range(0, PackJoinRules.MaxPerHour).Should().OnlyContain(_ => t.TryTake("1.2.3.4"));
        t.TryTake("1.2.3.4").Should().BeFalse();
        t.TryTake("5.6.7.8").Should().BeTrue();   // another address is not stopped
        clock.Now = clock.Now.AddHours(1).AddMinutes(1);
        t.TryTake("1.2.3.4").Should().BeTrue();   // an hour later it may again
    }

    [Test]
    public void The_notes_are_taken_out_of_the_address_but_the_rest_stays()
    {
        PackJoinRules.WithoutNotes("/film?genre=Krimi&markedfejl=x&nytnummer=1").Should().Be("/film?genre=Krimi");
        PackJoinRules.WithoutNotes("/film?nytnummer=1").Should().Be("/film");
        PackJoinRules.WithoutNotes("/film").Should().Be("/film");
    }

    [Test]
    public void The_confirmation_names_the_last_day_the_things_and_the_number()
    {
        var (subject, body) = PackJoinRules.Confirmation("12345678", 42, "tirsdag 8. december kl. 11.05", ["• Alien (nr. 7)"], 100);
        subject.Should().Contain("8. december");
        body.Should().Contain("(nr. 42)").And.Contain("• Alien (nr. 7)").And.Contain("1234 5678").And.Contain("100 kr");
        body.Should().Contain("kontant").And.NotContain("MobilePay");
    }

    [Test]
    public void The_mail_points_to_the_room_when_there_is_one()
    {
        var (subject, body) = PackJoinRules.Confirmation("12345678", 7, "fredag", ["• Alien"], 10, "https://snak.itmartin.dk/r/abc");
        subject.Should().StartWith("Jeg har lagt dine ting til side");
        body.Should().Contain("https://snak.itmartin.dk/r/abc").And.Contain("tage ting ud");
        PackJoinRules.Confirmation("12345678", 7, "fredag", ["• Alien"], 10).Body.Should().NotContain("snak.itmartin.dk");
    }
}
