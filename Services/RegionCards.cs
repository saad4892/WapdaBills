namespace WapdaBill.Services;

/// <summary>
/// Region cards on /regions (Saad 2026-12-12): each card shows an image at
/// its top, replaceable in Admin → Pages → Regions. The uploaded path is
/// stored in ContentSettings group "regioncards", key "{slug}.image";
/// empty or absent means the shipped illustration in /img/regions/.
/// Order matches SiteNav.RegionLandings.
/// </summary>
public static class RegionCards
{
    public const string Group = "regioncards";

    public sealed record Card(string Slug, string Name, string Href, string Alt)
    {
        /// <summary>Shipped illustration shown until Admin uploads a replacement.</summary>
        public string DefaultImage => $"/img/regions/{Slug}.jpg";

        /// <summary>ContentSettings key holding the uploaded image path.</summary>
        public string Key => Slug + ".image";
    }

    public static readonly IReadOnlyList<Card> All =
    [
        new("punjab", "Punjab", "/punjab-electricity-bills", "Punjab fields and Lahore skyline"),
        new("sindh", "Sindh", "/sindh-electricity-bills", "Karachi skyline, port and boats"),
        new("kpk", "KPK", "/kpk-electricity-bills", "Green valleys and hills in Khyber Pakhtunkhwa"),
        new("balochistan", "Balochistan", "/balochistan-electricity-bills", "Balochistan rocky hills and coast"),
        new("kashmir-gb", "Kashmir & GB", "/kashmir-gb-electricity-bills", "Snow-capped Karakoram peaks and an alpine lake")
    ];

    public static Card? ForHref(string href) =>
        All.FirstOrDefault(card => string.Equals(card.Href, href, StringComparison.OrdinalIgnoreCase));
}
