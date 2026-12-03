using FluentAssertions;
using ITMartinElPriser.Application;
using ITMartinElPriser.Domain;
using NUnit.Framework;

namespace ITMartinElPriser.Tests;

public class SupplierChoiceTests
{
    // A variable product: markup in øre and subscription in kr/month, both ex VAT.
    private static SupplierProduct Var(string company, double ore, double subMonthly, bool intro = false) =>
        new($"id-{company}", company, "Spot", false, ore / 100, 0, subMonthly, 0, 0, "", "https://example.dk", null, intro, null, null);

    private static SupplierProduct Fixed(string company, double kr) =>
        new($"id-{company}", company, "Fast", true, 0, kr, 0, 0, 0, "", "", null, false, null, null);

    private static List<SupplierProduct> Market() =>
    [
        Var("Dyr", 20, 30), Var("Billig", 4, 0), Var("Mellem", 8, 19), Var("Næsten", 5, 0), Var("Lidt", 6, 10),
        Var("Intro", 0, 0, intro: true),      // a short intro offer is not a real price
        Var("Forkert", 227, 23),              // elpris.dk once listed NRGi Time like this - cannot be right
        Fixed("Fast", 2.0),                   // fixed price includes the power: not comparable here
    ];

    [Test]
    public void The_cheapest_comes_first_and_odd_products_are_left_out()
    {
        var r = SupplierChoice.Rank(Market(), 3000)!;
        r.Top.Select(p => p.Company).Should().Equal("Billig", "Næsten", "Lidt");
        r.Count.Should().Be(5);
        // 4 øre x 3000 kWh = 120 kr, + VAT = 150 kr.
        r.CheapestKr.Should().BeApproximately(150, 1e-9);
    }

    [Test]
    public void The_median_is_the_middle_product()
    {
        // Yearly ex VAT: 120, 150, 300, 468, 960 -> middle 300 -> 375 incl. VAT.
        SupplierChoice.Rank(Market(), 3000)!.MedianKr.Should().BeApproximately(375, 1e-9);
    }

    [Test]
    public void Too_few_products_or_a_silly_kwh_give_no_answer()
    {
        SupplierChoice.Rank(Market().Take(3), 3000).Should().BeNull();
        SupplierChoice.Rank(Market(), 50).Should().BeNull();
        SupplierChoice.Rank(Market(), 60000).Should().BeNull();
    }

    [Test]
    public void The_real_bill_example_uses_the_family_bill_at_3100_kWh()
    {
        var e = SupplierChoice.Example(Market())!;
        // (0.072 x 3100 + 23.2 x 12) x 1.25 = (223.2 + 278.4) x 1.25 = 627 kr; cheapest 4 øre x 3100 x 1.25 = 155 kr.
        e.BillKr.Should().BeApproximately(627, 1e-9);
        e.CheapestKr.Should().BeApproximately(155, 1e-9);
        e.DifferenceKr.Should().BeApproximately(472, 1e-9);
    }

    [TestCase("Konstant Net A/S", "151")]
    [TestCase("N1 A/S", "131")]
    [TestCase("Radius Elnet", "791")]
    [TestCase("Ukendt Net", null)]
    [TestCase("", null)]
    public void Grid_area_from_the_grid_company(string name, string? area) =>
        SupplierChoice.GridAreaFor(name).Should().Be(area);

    [TestCase("VindstødA/S", "Vindstød A/S")]
    [TestCase("NordiskEnergi", "Nordisk Energi")]
    [TestCase("UngstromApS", "Ungstrom ApS")]
    [TestCase("ModstrømDanmarkA/S", "Modstrøm Danmark A/S")]
    [TestCase("NRGi Elhandel A/S", "NRGi Elhandel A/S")]
    [TestCase("Gasel", "Gasel")]
    public void Company_names_get_their_spaces(string raw, string shown) =>
        SupplierChoice.TidyCompany(raw).Should().Be(shown);

    private sealed class FakeCatalog(List<SupplierProduct> products, bool fail = false) : ISupplierSource
    {
        public DateTime? FetchedUtc => fail ? null : new DateTime(2026, 12, 3, 8, 0, 0, DateTimeKind.Utc);
        public string? AskedArea { get; private set; }
        public Task<List<SupplierProduct>> GetAsync(string? gridArea = null)
        {
            AskedArea = gridArea;
            return fail ? throw new HttpRequestException("down") : Task.FromResult(products);
        }
    }

    private sealed class Prefs(HouseholdSettings s) : IHouseholdPrefs
    {
        public HouseholdSettings Get() => s;
        public Task<HouseholdSettings> GetAsync() => Task.FromResult(s);
        public Task SaveAsync(HouseholdSettings settings) => Task.CompletedTask;
    }

    [Test]
    public async Task The_use_case_asks_for_the_household_s_grid_area()
    {
        var catalog = new FakeCatalog(Market());
        var a = await new ChooseSupplierUseCases(catalog, new Prefs(new HouseholdSettings { GridName = "Konstant Net A/S" })).FindAsync(3000);
        catalog.AskedArea.Should().Be("151");
        a.Ranking!.Cheapest.Company.Should().Be("Billig");
        a.Example.Should().NotBeNull();
    }

    [Test]
    public async Task Elpris_dk_down_gives_no_ranking_instead_of_an_error()
    {
        var a = await new ChooseSupplierUseCases(new FakeCatalog([], fail: true), new Prefs(new HouseholdSettings())).FindAsync(3000);
        a.Ranking.Should().BeNull();
        a.Example.Should().BeNull();
    }
}
