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

// "Sell all CDs as packages until next pictures" (2026-11-28).
public class CdPackTests
{
    [Test]
    public void Every_cd_goes_in_the_10_kr_bin_sold_as_packs_of_10_also_a_valuable_or_rare_one()
    {
        // 2026-11-30 (user: "all the cds should just be in packages as well"): no CD keeps its own price any more.
        var unsure = new Item { Kind = Kinds.Cd, Title = "Dark cover (unknown)", Confidence = 0.3 };
        var dear = new Item { Kind = Kinds.Cd, Title = "Moondance", Confidence = 1, PriceHint = 60, PricesAt = DateTime.UtcNow };
        Shop.DealFor(unsure, []).Should().Be("CD: 10 for 100 kr");
        Shop.DealFor(dear, []).Should().Be("CD: 10 for 100 kr");
        Shop.DealFor(new Item { Kind = Kinds.Cd, Title = "x", Rare = true }, []).Should().Be("CD: 10 for 100 kr");
        ShopDeals.CdPerPiece.Packs(23).Single().Should().Be(new ShopPack("Pakke: 10 blandede CD'er – CD", 10, 100, 2, ShopDeals.CdPerPiece.Kinds));
    }
}

// Optælling (2026-11-28): a box marked Optælling gets the counting hint; other boxes their capture button's.
public class LotCountTests
{
    [Test]
    public void Only_an_Optaelling_box_is_read_as_counted_lots()
    {
        LotCount.IsHint(LotCount.HintFor(LotCount.Kind)).Should().BeTrue();
        LotCount.HintFor("Film").Should().Be(CaptureKinds.HintFor("Film"));
        LotCount.IsHint(LotCount.HintFor(null)).Should().BeFalse();
    }
}


public class SeasonBoxTests
{
    [Test]
    public void A_season_box_is_not_in_the_film_pack_a_single_dvd_is()
    {
        Shop.DealFor(new Item { Kind = Kinds.Dvd, Title = "Dexter – Season 1", Confidence = 1 }, []).Should().Be(ShopDeals.SeasonPack.Name);   // 4 for 100 since 2026-11-30  // ONLY PACKAGES 2026-11-30
        Shop.DealFor(new Item { Kind = Kinds.Dvd, Title = "CSI: NY – The Complete First Series", Confidence = 0.4 }, []).Should().Be(ShopDeals.SeasonPack.Name);
        Shop.DealFor(new Item { Kind = Kinds.Dvd, Title = "Chocolat", Confidence = 1 }, []).Should().Be(ShopDeals.FilmPack.Name);
    }
}

public class BookPackTests
{
    [Test]
    public void Ordinary_books_3_for_100_better_ones_2_for_100_interesting_keep_their_price()
    {
        var now = DateTime.UtcNow;
        Shop.DealFor(new Item { Kind = Kinds.Bog, Title = "A", Confidence = 1, PriceHint = 25, PricesAt = now }, []).Should().Be("Bøger: 3 for 100 kr");
        Shop.DealFor(new Item { Kind = Kinds.Bog, Title = "B", Confidence = 1, PriceHint = 50, PricesAt = now }, []).Should().Be("Gode bøger: 2 for 100 kr");
        Shop.DealFor(new Item { Kind = Kinds.Bog, Title = "C", Confidence = 0.3, PriceHint = 50, PricesAt = now }, []).Should().Be("Bøger: 3 for 100 kr");
        Shop.DealFor(new Item { Kind = Kinds.Bog, Title = "D", Confidence = 1, PriceHint = 90, PricesAt = now }, []).Should().Be("Gode bøger: 2 for 100 kr");  // ONLY PACKAGES 2026-11-30
        ShopDeals.BookPack.PieceKr.Should().Be(33);
    }
}
