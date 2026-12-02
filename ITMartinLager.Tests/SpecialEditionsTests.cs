using FluentAssertions;
using ITMartinLager.Domain;
using ITMartinVarer.Contracts;
using NUnit.Framework;

namespace ITMartinLager.Tests;

// 2026-12-02: Pratchett "Maskarade" printed for "Maskerade" - a misspelled cover or a Fejltryk/Trykvariant/Signeret note
// makes the thing rare (out of packs, into Vurdering), with the reason in its note.
public class SpecialEditionsTests
{
    private static Found Book(string title, string known = "", string note = "") =>
        new(Kinds.Bog, title, "Terry Pratchett", "", "", 2014, "", "God", 1, 0.9, note, KnownTitle: known);

    [Test]
    public void A_misspelled_title_is_marked_rare_with_both_titles_in_the_note()
    {
        var item = Item.From(Book("Maskarade", known: "Maskerade"), null, null);
        item.Rare.Should().BeTrue();
        item.Note.Should().Contain("Mulig fejltryk").And.Contain("»Maskarade«").And.Contain("»Maskerade«");
        item.Title.Should().Be("Maskarade", "the price search must look for the title as printed");
    }

    [Test]
    public void The_same_title_in_other_case_or_punctuation_is_not_a_misprint()
    {
        Item.From(Book("Maskerade", known: "MASKERADE"), null, null).Rare.Should().BeFalse();
        Item.From(Book("Guards! Guards!", known: "Guards Guards"), null, null).Rare.Should().BeFalse();
        Item.From(Book("Maskerade"), null, null).Rare.Should().BeFalse();
    }

    [TestCase("Fejltryk på ryggen", "Fejltryk")]
    [TestCase("Trykvariant uden dato", "Trykvariant")]
    [TestCase("Signeret af forfatteren", "Signeret")]
    public void The_readers_special_words_mark_it_rare(string note, string mark)
    {
        var item = Item.From(Book("Mort", note: note), null, null);
        item.Rare.Should().BeTrue();
        item.Note.Should().Contain("Særlig udgave: " + mark);
    }

    [TestCase("Ikke signeret")]
    [TestCase("Usigneret eksemplar")]
    [TestCase("Intet fejltryk")]
    [TestCase("Lidt slidt i hjørnet")]
    public void Negated_or_ordinary_notes_do_not(string note) =>
        Item.From(Book("Mort", note: note), null, null).Rare.Should().BeFalse();

    [Test]
    public void The_reason_is_written_once()
    {
        var f = Book("Maskarade", known: "Maskerade");
        var item = Item.From(f, null, null);
        SpecialEditions.Apply(item, f);
        item.Note.Split("Mulig fejltryk").Length.Should().Be(2);
    }
}
