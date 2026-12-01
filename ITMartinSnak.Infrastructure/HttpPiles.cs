using System.Net.Http.Json;
using System.Text.Json;
using ITMartinSnak.Application;

namespace ITMartinSnak.Infrastructure;

// Bogshoppen Salg's shop API (/api/butik/bunker), server to server with the shop key (header X-Shop-Key = Salg__ShopKey).
// Snak__SalgApi = http://10.0.0.200:9154 (both on the photoserver). Not set = no pile in any room.
public sealed class HttpPiles(HttpClient http, string baseUrl, string key) : IPiles
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public bool Enabled => baseUrl.Length > 0 && key.Length >= 12;

    private sealed record PileList(List<Pile> Piles);
    private sealed record Act(string Customer, int ItemId, string? Text, int Kr);

    private HttpRequestMessage Req(HttpMethod m, string path, object? body = null)
    {
        var r = new HttpRequestMessage(m, baseUrl.TrimEnd('/') + path);
        r.Headers.Add("X-Shop-Key", key);
        if (body is not null) r.Content = JsonContent.Create(body, options: Web);
        return r;
    }

    public async Task<List<Pile>> ForAsync(string customer, CancellationToken ct = default)
    {
        if (!Enabled) return [];
        try
        {
            using var res = await http.SendAsync(Req(HttpMethod.Get, $"/api/butik/bunker/{Uri.EscapeDataString(customer)}"), ct);
            return res.IsSuccessStatusCode ? (await res.Content.ReadFromJsonAsync<PileList>(Web, ct))?.Piles ?? [] : [];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return []; }
    }

    public async Task<PileAnswer> ActAsync(int orderId, string act, string customer, int itemId, string? text, int kr, CancellationToken ct = default)
    {
        if (!Enabled) return new(false, "Bunken er ikke slået til.");
        try
        {
            using var res = await http.SendAsync(Req(HttpMethod.Post, $"/api/butik/bunker/{orderId}/{Uri.EscapeDataString(act)}", new Act(customer, itemId, text, kr)), ct);
            return res.IsSuccessStatusCode ? await res.Content.ReadFromJsonAsync<PileAnswer>(Web, ct) ?? new(false, "Det gik ikke.") : new(false, "Det gik ikke – prøv igen om lidt.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return new(false, "Butikken svarer ikke lige nu – prøv igen om lidt."); }
    }
}

public static class PileRegistration
{
    /// <summary>Snak__SalgApi + Snak__SalgKey (= Salg__ShopKey). Without them no room shows a pile.</summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddSnakPiles(this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        string? baseUrl, string? key)
    {
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton<IPiles>(services,
            _ => new HttpPiles(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }, baseUrl ?? "", key ?? ""));
        return services;
    }
}
