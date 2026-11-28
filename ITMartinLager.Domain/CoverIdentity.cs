using ITMartinVarer.Contracts;

namespace ITMartinLager.Domain;

/// <summary>A release/film/book a free catalogue offers for what the AI read, with its front cover picture.</summary>
public sealed record CoverCandidate(string Title, string Artist, int? Year, string ImageUrl, string Source);

// Which thing is it - told by the cover (user 2026-11-28: "cds should as Anders And blade use the cover as well ... and also for
// other products"). The AI read "Rammstein" on a CD that says Ramshackle; the catalogue's covers for "Rammstein" do not match our
// photo, so it is not confirmed. A cover with CoverMatch.SameFrom points or more is the same thing: its title, artist and year are
// taken and the reading counts as sure. Tested 2026-11-28: Van Morrison 33 points; wrong or missing releases 6-11.
public static class CoverIdentity
{
    public const string NoMatchNote = "Omslaget passer ikke med";

    /// <summary>The kinds a free catalogue has front covers for.</summary>
    public static bool HasCatalogue(string kind) => kind is Kinds.Cd or Kinds.Vinyl or Kinds.Kassette
        or Kinds.Dvd or Kinds.BluRay or Kinds.Vhs or Kinds.Bog;

    /// <summary>Worth a try: a catalogue kind, something read, our own cover-shaped photo, and not already tried without luck.</summary>
    public static bool Checkable(Item i) => HasCatalogue(i.Kind) && (i.Title.Trim() != "" || i.Artist.Trim() != "")
        && i.ItemPhoto != "" && CoverMatch.CoverShaped(i.PhotoW, i.PhotoH) && !i.Note.Contains(NoMatchNote);

    /// <summary>The best candidate when it shows the same cover, else null.</summary>
    public static (CoverCandidate Candidate, int Points)? Best(IEnumerable<(CoverCandidate Candidate, int Points)> compared) =>
        compared.OrderByDescending(x => x.Points).FirstOrDefault() is { Candidate: not null } best && best.Points >= CoverMatch.SameFrom
            ? best : null;

    /// <summary>Same cover: the catalogue's names, and sure.</summary>
    public static void Confirm(Item i, CoverCandidate c, int points)
    {
        if (c.Title.Trim() != "") i.Title = c.Title.Trim();
        if (c.Artist.Trim() != "") i.Artist = c.Artist.Trim();
        i.Year ??= c.Year;
        i.Confidence = 1;
        i.Note = AddNote(i.Note, $"Bekræftet af omslaget ({c.Source}, {points} punkter)");
    }

    /// <summary>No cover matched: stays for a person, who now knows the reading is probably wrong.</summary>
    public static void NoMatch(Item i) =>
        i.Note = AddNote(i.Note, $"{NoMatchNote} »{(i.Artist != "" ? i.Artist + " – " : "")}{i.Title}« – nok læst forkert");

    private static string AddNote(string note, string add) => (note.Trim() == "" ? add : note.Trim() + " · " + add) is var s && s.Length > 1000 ? s[..1000] : s;
}
