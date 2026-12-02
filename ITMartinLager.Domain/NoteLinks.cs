using System.Text.RegularExpressions;

namespace ITMartinLager.Domain;

/// <summary>Web addresses written in a thing's note (user 2026-12-02: price sources on Pratchett "Maskarade" - "and links"),
/// so the item page can show them as links. Only http/https; trailing punctuation is not part of the address.</summary>
public static partial class NoteLinks
{
    public sealed record Link(string Url, string Label);

    public static IReadOnlyList<Link> Find(string? note) =>
        UrlRx().Matches(note ?? "").Select(m => m.Value.TrimEnd('.', ',', ';', ')'))
            .Where(u => Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "http" || x.Scheme == "https"))
            .Distinct()
            .Select(u => new Link(u, Label(u)))
            .ToList();

    private static string Label(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) ? (u.Host.StartsWith("www.") ? u.Host[4..] : u.Host) : url;

    [GeneratedRegex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRx();
}
