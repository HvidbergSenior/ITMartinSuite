using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Application;

/// <summary>"Find dit elselskab" in the free app: the ranking for the household's grid area and the real-bill example,
/// from elpris.dk (Forsyningstilsynet) via the catalogue port. The page only shows.</summary>
public sealed class ChooseSupplierUseCases(ISupplierSource catalog, IHouseholdPrefs prefs)
{
    public sealed record Answer(SupplierRanking? Ranking, RealBillExample? Example, string GridName, DateTime? FetchedUtc);

    /// <param name="kwh">The household's yearly use from the bill. Null = only the example.</param>
    public async Task<Answer> FindAsync(double? kwh)
    {
        var s = await prefs.GetAsync();
        List<SupplierProduct> all;
        try { all = await catalog.GetAsync(SupplierChoice.GridAreaFor(s.GridName)); }
        catch { all = []; }   // elpris.dk down: the page says so
        return new(kwh is { } k ? SupplierChoice.Rank(all, k) : null, SupplierChoice.Example(all), s.GridName, catalog.FetchedUtc);
    }
}
