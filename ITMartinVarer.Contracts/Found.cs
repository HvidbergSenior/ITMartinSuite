namespace ITMartinVarer.Contracts;

// What was read off a cover or looked up by barcode - the product info Lager stores with the item. Not saved yet.
public sealed record Found(string Kind, string Title, string Artist, string Series, string Number, int? Year,
    string Platform, string Condition, int Quantity, double Confidence, string Note, string Interest = "", string Barcode = "",
    decimal? PriceHint = null, string EditionHint = "", string Usage = "", string Publisher = "", PhotoArea? Area = null,
    string Language = "", bool Kolofon = false, string Edition = "",
    // The price written on the thing itself (user 2026-11-15: "for instance agression book says 69 on it") - a sticker, label or pencil.
    int? StickerKr = null,
    // Where that price sticker sits in the pile photo (user 2026-11-15, option 1: "cover the sticker") - covered on the cut-out.
    PhotoArea? StickerArea = null,
    // The work's well-known title when the cover spells it differently (user 2026-12-02: Pratchett "Maskarade" printed for
    // "Maskerade") - a possible printing error, so Lager marks it rare for a person and Rico. Empty when the cover is right.
    string KnownTitle = "");

// Where one thing lies in the pile photo it was read from, as parts of the width and height (0-1, left/top first) - so
// Lager can cut out a picture of just that thing (user 2026-10-31: "there should be pictures on each item").
public sealed record PhotoArea(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Null when the numbers are not a real area inside the photo.</summary>
    /// <param name="min">Smallest width/height that counts - a price sticker in a pile photo is small, so it asks for less.</param>
    public static PhotoArea? From(IReadOnlyList<double>? box, double min = 0.02)
    {
        if (box is not { Count: 4 }) return null;
        double l = Math.Clamp(box[0], 0, 1), t = Math.Clamp(box[1], 0, 1), r = Math.Clamp(box[2], 0, 1), b = Math.Clamp(box[3], 0, 1);
        return r - l >= min && b - t >= min ? new(l, t, r, b) : null;
    }
}

// What the AI read on one kolofon photo (the back of the title page).
public sealed record KolofonReading(string? Isbn, string? Edition, int? Year, string? Publisher, string? Note);
