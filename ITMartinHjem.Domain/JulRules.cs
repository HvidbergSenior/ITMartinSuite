namespace ITMartinHjem.Domain;

/// <summary>Christmas on bogshoppen.dk (user 2026-11-30: "some kind of christmas theme... Buy a package of books etc", "Make it red
/// with snow and nisser but not AI like"): red colours, plain falling snow, a banner about packs as gifts. On by the date by
/// itself - from 25 November to 26 December - so nobody has to remember to switch it on or off.</summary>
public static class JulRules
{
    public static bool On(DateTime day) =>
        (day.Month == 11 && day.Day >= 25) || (day.Month == 12 && day.Day <= 26);

    /// <summary>Days to Christmas Eve, for the banner ("24 dage til jul"); null after the 24th.</summary>
    public static int? DaysToEve(DateTime day)
    {
        var eve = new DateTime(day.Year, 12, 24);
        var days = (eve - day.Date).Days;
        return days is >= 0 and <= 40 ? days : null;
    }
}
