using ITMartinElPriser.Domain;
using ITMartinMinElbil.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace ITMartinMinElbil.Application;

/// <summary>Average all-in price at night (kl. 0-6) in a price area - what charging at home costs on a spot contract.</summary>
public sealed record NightPrice(string Area, double KrPerKwh, DateOnly Date, string Source);

/// <summary>Port: tonight's home price. Null when the price service does not answer - the page then uses its own default.</summary>
public interface INightPriceSource
{
    Task<NightPrice?> GetAsync(string area, CancellationToken ct);
}

public sealed record StartValues(
    IReadOnlyList<CarModel> Cars,
    IReadOnlyList<(string Id, string Name, double KrPerKwh, string Note)> Operators,
    NightPrice? Night,
    double DefaultHomeKrPerKwh);

public sealed class Subscriptions(INightPriceSource night, TimeProvider clock)
{
    /// <summary>Used when the price service is down - roughly a winter night on a spot contract incl. tariffs and moms.</summary>
    public const double FallbackHomeKrPerKwh = 2.00;

    public static string CleanArea(string? area) => area?.ToUpperInvariant() == "DK2" ? "DK2" : "DK1";

    public async Task<StartValues> StartAsync(string? area, CancellationToken ct)
    {
        var price = await night.GetAsync(CleanArea(area), ct);
        return new(ChargeCatalog.Cars, ChargeCatalog.AssociationOperators, price,
            price is null ? FallbackHomeKrPerKwh : Math.Round(price.KrPerKwh, 2));
    }

    public SubscriptionResult Compare(Needs needs) =>
        SubscriptionCheck.Compare(needs, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
}

public static class DependencyInjection
{
    public static IServiceCollection AddMinElbilApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<Subscriptions>();
        return services;
    }
}
