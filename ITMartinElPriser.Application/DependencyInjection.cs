using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ITMartinElPriser.Application;

public static class DependencyInjection
{
    /// <summary>The free app's use cases. The ports come from AddElPriserSources/AddElPriserApp (and the Server's cookie prefs).</summary>
    public static IServiceCollection AddElPriserApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<GetPriceSnapshot>();
        services.AddSingleton<ForecastUseCases>();
        services.AddSingleton<PushUseCases>();
        services.AddSingleton<NotifyUseCases>();
        services.AddSingleton<BillCheckUseCases>();
        services.AddScoped<FrontPageUseCases>();
        services.AddScoped<MonthBillUseCases>();
        services.AddScoped<ChooseSupplierUseCases>();
        return services;
    }

    /// <summary>MinElpris' use cases. The ports (household, meter) come from the MinElpris Server, one per logged-in household.</summary>
    public static IServiceCollection AddMinElprisApplication(this IServiceCollection services)
    {
        services.AddScoped<MinFrontPageUseCases>();
        services.AddScoped<RunMeasuringUseCases>();
        services.TryAddSingleton<ForecastUseCases>();   // "De næste dage – et gæt", like the free front page (2026-12-03)
        return services;
    }
}
