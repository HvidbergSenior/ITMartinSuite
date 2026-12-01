using ITMartinElPriser.Domain;

namespace ITMartinElPriser.Application;

/// <summary>The household's own meter (eloverblik): kWh per quarter-hour, Danish wall-clock time.</summary>
public interface IMeterReadings
{
    DateOnly? LatestDay { get; }
    IReadOnlyDictionary<DateTime, double> Quarters(DateOnly fromInclusive, DateOnly toInclusive);
    /// <summary>kWh per whole hour in [from, to), keyed by the hour's start.</summary>
    IReadOnlyDictionary<DateTime, double> Hours(DateOnly fromInclusive, DateOnly toExclusive);
}
