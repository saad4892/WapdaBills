namespace WapdaBill.Services;

public sealed record RegionOption(string Key, string Label, string Detail);

/// <summary>How a provider's bill is fetched. PITC providers share the
/// ASP.NET form flow; K-Electric runs its own system (13-digit account
/// number + its own captcha), so it stays a guidance provider until its
/// official flow can be fetched reliably — never a fake result.</summary>
public enum BillProviderKind { Pitc, External }

/// <summary>Generic per-provider bill configuration (Saad 2026-12-27):
/// each provider declares its own number format instead of the site
/// assuming the mainland 14-digit reference everywhere. A future bill
/// type (gas, water, another electricity provider) is added by adding a
/// catalog entry with its config — endpoint, digit length, label, U/R
/// use and customer-ID support — not by special-casing controllers.</summary>
public sealed record BillProviderConfig(
    BillProviderKind Kind,
    string? Endpoint,
    int ReferenceDigits,
    string NumberLabel,
    bool UsesRu = true,
    bool SupportsCustomerId = true,
    int CustomerIdMinDigits = 8,
    int CustomerIdMaxDigits = 14)
{
    public static BillProviderConfig Pitc(string slug, int referenceDigits = 14) =>
        new(BillProviderKind.Pitc, slug, referenceDigits,
            $"Enter {referenceDigits}-Digit Reference Number");

    public static BillProviderConfig External(int digits, string label) =>
        new(BillProviderKind.External, null, digits, label,
            UsesRu: false, SupportsCustomerId: false);
}

public sealed class DiscoCompany
{
    public required string Code { get; init; }

    public required string ShortName { get; init; }

    public required string FullName { get; init; }

    public required string[] Regions { get; init; }

    public required string Coverage { get; init; }

    /// <summary>Logo file under wwwroot/img/discos/ (real DISCO logo,
    /// sourced from the official site). Null renders a monogram.</summary>
    public string? Logo { get; init; }

    public string? Slug { get; init; }

    public required string Color { get; init; }

    public string? ExternalUrl { get; init; }

    public string? Note { get; init; }

    /// <summary>Bill-fetch configuration for this provider. Defaults to
    /// the mainland PITC format (14-digit reference + U/R) using Slug.</summary>
    public BillProviderConfig Provider { get; init; } =
        new(BillProviderKind.Pitc, null, 14, "Enter 14-Digit Reference Number");

    public bool UsesPitc => Provider.Kind == BillProviderKind.Pitc
        && !string.IsNullOrWhiteSpace(Provider.Endpoint ?? Slug);

    /// <summary>PITC page slug for this provider (config endpoint wins).</summary>
    public string? PitcSlug => Provider.Endpoint ?? Slug;
}

public static class DiscoCatalog
{
    public static readonly IReadOnlyList<RegionOption> Regions =
    [
        new("Punjab", "Punjab", "Lahore, Gujranwala, Faisalabad, Multan, Rawalpindi"),
        new("Islamabad", "Islamabad", "Capital territory and Rawalpindi division"),
        new("Khyber Pakhtunkhwa", "Khyber Pakhtunkhwa", "Hazara, Peshawar, merged districts"),
        new("Sindh", "Sindh", "Hyderabad, Sukkur, Karachi"),
        new("Balochistan", "Balochistan", "Quetta and the rest of the province")
    ];

    public static readonly IReadOnlyList<DiscoCompany> All =
    [
        new()
        {
            Code = "lesco",
            ShortName = "LESCO",
            FullName = "Lahore Electric Supply Company",
            Regions = ["Punjab"],
            Coverage = "Lahore, Kasur, Sheikhupura, Nankana Sahib, Okara",
            Logo = "lesco.webp",
            Slug = "lescobill",
            Color = "#c45c26"
        },
        new()
        {
            Code = "gepco",
            ShortName = "GEPCO",
            FullName = "Gujranwala Electric Power Company",
            Regions = ["Punjab"],
            Coverage = "Gujranwala, Sialkot, Gujrat, Narowal, Hafizabad, Mandi Bahauddin",
            Logo = "gepco.webp",
            Slug = "gepcobill",
            Color = "#1f7a4d"
        },
        new()
        {
            Code = "fesco",
            ShortName = "FESCO",
            FullName = "Faisalabad Electric Supply Company",
            Regions = ["Punjab"],
            Coverage = "Faisalabad, Sargodha, Jhang, Toba Tek Singh, Chiniot, Mianwali, Khushab, Bhakkar",
            Logo = "fesco.webp",
            Slug = "fescobill",
            Color = "#b45309"
        },
        new()
        {
            Code = "iesco",
            ShortName = "IESCO",
            FullName = "Islamabad Electric Supply Company",
            Regions = ["Punjab", "Islamabad"],
            Coverage = "Islamabad, Rawalpindi, Attock, Jhelum, Chakwal",
            Logo = "iesco.webp",
            Slug = "iescobill",
            Color = "#1d4e89"
        },
        new()
        {
            Code = "mepco",
            ShortName = "MEPCO",
            FullName = "Multan Electric Power Company",
            Regions = ["Punjab"],
            Coverage = "Multan, Bahawalpur, Bahawalnagar, Rahim Yar Khan, D.G. Khan, Muzaffargarh, Vehari, Sahiwal, Lodhran, Layyah",
            Logo = "mepco.webp",
            Slug = "mepcobill",
            Color = "#9f1239"
        },
        new()
        {
            Code = "hazeco",
            ShortName = "HAZECO",
            FullName = "Hazara Electric Supply Company",
            Regions = ["Khyber Pakhtunkhwa"],
            Coverage = "Abbottabad, Mansehra, Haripur, Battagram, Kohistan",
            Logo = "hazeco.webp",
            Slug = "hazecobill",
            Color = "#0369a1"
        },
        new()
        {
            Code = "pesco",
            ShortName = "PESCO",
            FullName = "Peshawar Electric Supply Company",
            Regions = ["Khyber Pakhtunkhwa"],
            Coverage = "Peshawar, Mardan, Charsadda, Nowshera, Swabi, Kohat, Bannu, D.I. Khan",
            Logo = "pesco.png",
            Slug = "pescobill",
            Color = "#0f766e"
        },
        new()
        {
            Code = "tesco",
            ShortName = "TESCO",
            FullName = "Tribal Electric Supply Company",
            Regions = ["Khyber Pakhtunkhwa"],
            Coverage = "Merged tribal districts",
            Logo = "tesco.webp",
            Slug = "tescobill",
            Color = "#6d28d9"
        },
        new()
        {
            Code = "hesco",
            ShortName = "HESCO",
            FullName = "Hyderabad Electric Supply Company",
            Regions = ["Sindh"],
            Coverage = "Hyderabad, Mirpurkhas, Shaheed Benazirabad, Thatta, Badin",
            Logo = "hesco.webp",
            Slug = "hescobill",
            Color = "#b45309"
        },
        new()
        {
            Code = "sepco",
            ShortName = "SEPCO",
            FullName = "Sukkur Electric Power Company",
            Regions = ["Sindh"],
            Coverage = "Sukkur, Larkana, Jacobabad, Shikarpur, Khairpur",
            Logo = "sepco.webp",
            Slug = "sepcobill",
            Color = "#0e7490"
        },
        new()
        {
            Code = "ke",
            ShortName = "K-Electric",
            FullName = "K-Electric",
            Regions = ["Sindh"],
            Coverage = "Karachi and adjoining areas",
            Logo = "ke.webp",
            Color = "#15803d",
            ExternalUrl = "https://ke.com.pk/bills-e-payments/",
            Provider = BillProviderConfig.External(13, "Enter 13-Digit K-Electric Account Number"),
            Note = "K-Electric is outside WAPDA billing. Its 13-digit account number is not on the PITC portal."
        },
        new()
        {
            Code = "qesco",
            ShortName = "QESCO",
            FullName = "Quetta Electric Supply Company",
            Regions = ["Balochistan"],
            Coverage = "Quetta, Khuzdar, Turbat, Sibi, Loralai, Zhob",
            Logo = "qesco.webp",
            Slug = "qescobill",
            Color = "#a16207"
        },
        new()
        {
            Code = "ajked",
            ShortName = "AJKED",
            FullName = "Azad Jammu & Kashmir Electricity Department",
            Regions = ["Kashmir"],
            Coverage = "Azad Jammu and Kashmir, 18-digit reference",
            Logo = "ajked.webp",
            Slug = "ajkbill",
            Color = "#166534",
            // Same PITC form flow as the mainland DISCOs, but the AJK
            // reference number is 18 digits (verified on the official
            // PITC AJK page) with the same U/R choice.
            Provider = BillProviderConfig.Pitc("ajkbill", referenceDigits: 18)
        }
    ];

    public static DiscoCompany? Find(string? code) =>
        All.FirstOrDefault(company => string.Equals(company.Code, code, StringComparison.OrdinalIgnoreCase));
}
