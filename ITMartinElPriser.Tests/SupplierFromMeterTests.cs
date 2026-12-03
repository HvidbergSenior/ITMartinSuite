using FluentAssertions;
using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Tests;

public class SupplierFromMeterTests
{
    
    [TestCase("NRGI Elhandel A/S", "nrgi-time")]
    [TestCase("Norlys Energi A/S", "norlys-flexel")]
    [TestCase("Andel Energi A/S", "andel-flexenergi")]
    public void Meter_company_picks_its_only_product(string company, string expected) =>
        SupplierPreset.FromMeterCompany(company)!.Id.Should().Be(expected);
    
    [TestCase(null)]
    [TestCase("")]
    [TestCase("OK a.m.b.a.")]
    [TestCase("Typisk")]
    public void Unknown_company_picks_nothing(string? company) =>
        SupplierPreset.FromMeterCompany(company).Should().BeNull();
}
