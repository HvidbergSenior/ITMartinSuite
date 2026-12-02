using FluentAssertions;
using ITMartinLager.Domain;
using NUnit.Framework;

namespace ITMartinLager.Tests;

public class NoteLinksTests
{
    [Test]
    public void Finds_each_address_once_without_trailing_punctuation_and_labels_it_by_site()
    {
        var links = NoteLinks.Find("Solgte: https://www.ebay.co.uk/sch/i.html?_nkw=Maskarade&LH_Sold=1. Forum: https://www.terrypratchettforums.com/threads/x.5330/, igen https://www.terrypratchettforums.com/threads/x.5330/");
        links.Select(l => l.Url).Should().Equal(
            "https://www.ebay.co.uk/sch/i.html?_nkw=Maskarade&LH_Sold=1",
            "https://www.terrypratchettforums.com/threads/x.5330/");
        links.Select(l => l.Label).Should().Equal("ebay.co.uk", "terrypratchettforums.com");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("Lille bule i hjørnet, ingen links")]
    [TestCase("javascript:alert(1) ftp://x.dk")]
    public void No_links_in_ordinary_notes(string? note) => NoteLinks.Find(note).Should().BeEmpty();
}
