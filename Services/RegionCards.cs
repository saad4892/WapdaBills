namespace WapdaBill.Services;

/// <summary>
/// Region cards on /regions (Saad 2026-12-12): each card shows an image at
/// its top, replaceable in Admin → Pages → Regions. The uploaded path is
/// stored in ContentSettings group "regioncards", key "{slug}.image";
/// empty or absent means the shipped real photo, seeded into server
/// uploads at /uploads/regions-real/ (Saad 2026-12-24: no animated images).
/// Order matches SiteNav.RegionLandings.
/// </summary>
public static class RegionCards
{
    public const string Group = "regioncards";

    public sealed record Card(string Slug, string Name, string Href, string Alt)
    {
        /// <summary>Shipped real photo (server uploads) shown until Admin uploads a replacement.</summary>
        public string DefaultImage => $"/uploads/regions-real/{Slug}.webp";

        /// <summary>ContentSettings key holding the uploaded image path.</summary>
        public string Key => Slug + ".image";
    }

    public static readonly IReadOnlyList<Card> All =
    [
        new("punjab", "Punjab", "/punjab-electricity-bills", "Badshahi Mosque in Lahore, Punjab"),
        new("sindh", "Sindh", "/sindh-electricity-bills", "Karachi skyline in Sindh"),
        new("kpk", "KPK", "/kpk-electricity-bills", "Swat river and green valleys in Khyber Pakhtunkhwa"),
        new("balochistan", "Balochistan", "/balochistan-electricity-bills", "Kund Malir beach and rocky hills in Balochistan"),
        new("kashmir-gb", "Kashmir & GB", "/kashmir-gb-electricity-bills", "Attabad Lake and Karakoram peaks in Gilgit-Baltistan")
    ];

    public static Card? ForHref(string href) =>
        All.FirstOrDefault(card => string.Equals(card.Href, href, StringComparison.OrdinalIgnoreCase));
}
