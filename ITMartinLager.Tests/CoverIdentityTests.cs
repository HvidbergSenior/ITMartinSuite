using FluentAssertions;
using ITMartinLager.Domain;
using ITMartinVarer.Contracts;

namespace ITMartinLager.Tests;

// Ret varerne by the cover (2026-11-28): "Rammstein" read on a Ramshackle CD - no catalogue cover matched, so it is not confirmed.
public class CoverIdentityTests
{
    private static CoverCandidate C(string t) => new(t, "Van Morrison", 1971, "https://x/1.jpg", "MusicBrainz");

    [Test]
    public void Only_a_matching_cover_confirms()
    {
        CoverIdentity.Best([(C("A"), 9), (C("B"), 11)]).Should().BeNull("6-11 points is noise");
        CoverIdentity.Best([(C("A"), 9), (C("Moondance"), 33)])!.Value.Candidate.Title.Should().Be("Moondance");
    }

    [Test]
    public void Confirmed_takes_the_catalogue_names_and_is_sure_no_match_gets_a_note_and_is_not_tried_again()
    {
        var i = new Item { Kind = Kinds.Cd, Title = "Van Morison", Confidence = 0.4, ItemPhoto = "p.jpg", PhotoW = 400, PhotoH = 400 };
        CoverIdentity.Checkable(i).Should().BeTrue();
        CoverIdentity.Confirm(i, C("Moondance"), 33);
        (i.Title, i.Artist, i.Year, i.Confidence).Should().Be(("Moondance", "Van Morrison", 1971, 1.0));

        var wrong = new Item { Kind = Kinds.Cd, Title = "Rammstein", Artist = "Rammstein", Confidence = 0.4, ItemPhoto = "p.jpg", PhotoW = 400, PhotoH = 400 };
        CoverIdentity.NoMatch(wrong);
        wrong.Note.Should().Contain("Omslaget passer ikke med »Rammstein – Rammstein«");
        CoverIdentity.Checkable(wrong).Should().BeFalse();
        CoverIdentity.Checkable(new Item { Kind = Kinds.AndersAnd, Title = "x", ItemPhoto = "p", PhotoW = 400, PhotoH = 400 }).Should().BeFalse();
    }
}
