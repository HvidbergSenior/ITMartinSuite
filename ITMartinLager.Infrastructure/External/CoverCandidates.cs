using System.Net.Http.Json;
using System.Text.Json;
using ITMartinLager.Application;
using ITMartinLager.Domain;
using ITMartinVarer.Contracts;

namespace ITMartinLager.Infrastructure.External;

// The free catalogues with front covers (2026-11-28, CoverIdentify). No AI, no paid key:
// - music: MusicBrainz search -> Cover Art Archive front-250 (Discogs gives no pictures without a login).
// - film: TMDb (Lager__TmdbKey, already used for genres) - the poster, which is the DVD front as a rule.
// - books: Open Library search -> covers.openlibrary.org.
// MusicBrainz asks for one call a second and answers 503 when busy (Lager's genre lookup shares the address): a pause and retries.
public sealed class CoverCandidates(HttpClient http, IConfiguration cfg, ILogger<CoverCandidates> log) : ICoverCandidates
{
    public const int Max = 5;
    private const string Ua = "BogshoppenLager/1.0 (ITMartin@Mensa.dk)";
    private static readonly SemaphoreSlim MusicBrainzGate = new(1, 1);
    private string TmdbKey => cfg["Lager:TmdbKey"] ?? "";

    public async Task<List<CoverCandidate>> FindAsync(Item item, CancellationToken ct)
    {
        try
        {
            return item.Kind switch
            {
                Kinds.Cd or Kinds.Vinyl or Kinds.Kassette => await MusicAsync(item, ct),
                Kinds.Dvd or Kinds.BluRay or Kinds.Vhs => await FilmAsync(item, ct),
                Kinds.Bog => await BookAsync(item, ct),
                _ => [],
            };
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogInformation("Cover catalogue failed for {Id}: {Message}", item.Id, ex.Message);
            return [];
        }
    }

    private async Task<List<CoverCandidate>> MusicAsync(Item i, CancellationToken ct)
    {
        string Q(string s) => "\"" + s.Replace("\"", "") + "\"";
        var query = i.Artist.Trim() != "" && i.Title.Trim() != "" && i.Title.Trim() != i.Artist.Trim()
            ? $"release:{Q(i.Title)} AND artist:{Q(i.Artist)}"
            : (i.Artist.Trim() != "" ? $"artist:{Q(i.Artist)}" : $"release:{Q(i.Title)}");
        var doc = await MusicBrainzAsync("https://musicbrainz.org/ws/2/release/?fmt=json&limit=" + Max + "&query=" + Uri.EscapeDataString(query), ct);
        if (doc is null || !doc.Value.TryGetProperty("releases", out var rels)) return [];
        var list = new List<CoverCandidate>();
        foreach (var r in rels.EnumerateArray())
        {
            var id = Str(r, "id");
            if (id == "") continue;
            var artist = r.TryGetProperty("artist-credit", out var ac) && ac.GetArrayLength() > 0 ? Str(ac[0], "name") : "";
            list.Add(new(Str(r, "title"), artist, YearOf(Str(r, "date")), $"https://coverartarchive.org/release/{id}/front-250", "MusicBrainz"));
        }
        return list;
    }

    private async Task<List<CoverCandidate>> FilmAsync(Item i, CancellationToken ct)
    {
        if (TmdbKey == "" || i.Title.Trim() == "") return [];
        var list = new List<CoverCandidate>();
        foreach (var kind in new[] { "movie", "tv" })
        {
            var doc = await GetAsync($"https://api.themoviedb.org/3/search/{kind}?api_key={TmdbKey}&include_adult=false&query={Uri.EscapeDataString(i.Title)}", ct);
            if (doc is null || !doc.Value.TryGetProperty("results", out var res)) continue;
            foreach (var r in res.EnumerateArray().Take(3))
            {
                var poster = Str(r, "poster_path");
                if (poster == "") continue;
                var title = Str(r, kind == "movie" ? "title" : "name");
                list.Add(new(title, "", YearOf(Str(r, kind == "movie" ? "release_date" : "first_air_date")), "https://image.tmdb.org/t/p/w342" + poster, "TMDb"));
            }
        }
        return list.Take(Max).ToList();
    }

    private async Task<List<CoverCandidate>> BookAsync(Item i, CancellationToken ct)
    {
        if (i.Title.Trim() == "") return [];
        var url = "https://openlibrary.org/search.json?fields=title,author_name,first_publish_year,cover_i&limit=" + Max + "&title=" + Uri.EscapeDataString(i.Title)
            + (i.Artist.Trim() != "" ? "&author=" + Uri.EscapeDataString(i.Artist) : "");
        var doc = await GetAsync(url, ct);
        if (doc is null || !doc.Value.TryGetProperty("docs", out var docs)) return [];
        var list = new List<CoverCandidate>();
        foreach (var d in docs.EnumerateArray())
        {
            if (!d.TryGetProperty("cover_i", out var c) || c.ValueKind != JsonValueKind.Number) continue;
            var author = d.TryGetProperty("author_name", out var a) && a.GetArrayLength() > 0 ? a[0].GetString() ?? "" : "";
            int? year = d.TryGetProperty("first_publish_year", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32() : null;
            list.Add(new(Str(d, "title"), author, year, $"https://covers.openlibrary.org/b/id/{c.GetInt64()}-M.jpg", "Open Library"));
        }
        return list;
    }

    private async Task<JsonElement?> MusicBrainzAsync(string url, CancellationToken ct)
    {
        await MusicBrainzGate.WaitAsync(ct);
        try
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(1200 + attempt * 2000), ct);
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd(Ua);
                req.Headers.Accept.ParseAdd("application/json");
                using var res = await http.SendAsync(req, ct);
                if ((int)res.StatusCode == 503) continue;
                if (!res.IsSuccessStatusCode) return null;
                return (await res.Content.ReadFromJsonAsync<JsonElement>(ct)).Clone();
            }
            return null;
        }
        finally { MusicBrainzGate.Release(); }
    }

    private async Task<JsonElement?> GetAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.UserAgent.ParseAdd(Ua);
        req.Headers.Accept.ParseAdd("application/json");
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode) return null;
        return (await res.Content.ReadFromJsonAsync<JsonElement>(ct)).Clone();
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static int? YearOf(string date) => date.Length >= 4 && int.TryParse(date[..4], out var y) && y > 1900 ? y : null;
}
