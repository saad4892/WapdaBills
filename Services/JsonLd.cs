using System.Text.Json;

namespace WapdaBill.Services;

/// <summary>
/// Builds JSON-LD structured data. Keys are written as literal strings
/// (dictionaries), so "@context" and "@type" come out exactly — the old
/// homepage code built them with a global string Replace on "type", which
/// would also have rewritten the word "type" inside a question or answer.
/// </summary>
public static class JsonLd
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static string Script(object data) =>
        "<script type=\"application/ld+json\">" + JsonSerializer.Serialize(data, Options) + "</script>";

    private static Dictionary<string, object?> Graph(params Dictionary<string, object?>[] items) =>
        new()
        {
            ["@context"] = "https://schema.org",
            ["@graph"] = items
        };

    /// <summary>Organization + WebSite, for the homepage.</summary>
    public static string OrganizationAndWebSite(string origin) => Script(Graph(
        new Dictionary<string, object?>
        {
            ["@type"] = "Organization",
            ["@id"] = origin + "/#organization",
            ["name"] = "iWAPDA Bills",
            ["url"] = origin + "/",
            ["description"] = "Free helper to check Pakistan electricity duplicate bills online for every distribution company."
        },
        new Dictionary<string, object?>
        {
            ["@type"] = "WebSite",
            ["@id"] = origin + "/#website",
            ["url"] = origin + "/",
            ["name"] = "iWAPDA Bills",
            ["publisher"] = new Dictionary<string, object?> { ["@id"] = origin + "/#organization" }
        }));

    /// <summary>WebPage + BreadcrumbList for a content page.</summary>
    public static string WebPage(string origin, string url, string name, string description,
        IReadOnlyList<(string Name, string Url)> breadcrumbs) => Script(Graph(
        new Dictionary<string, object?>
        {
            ["@type"] = "WebPage",
            ["@id"] = url,
            ["url"] = url,
            ["name"] = name,
            ["description"] = description,
            ["isPartOf"] = new Dictionary<string, object?> { ["@id"] = origin + "/#website" }
        },
        new Dictionary<string, object?>
        {
            ["@type"] = "BreadcrumbList",
            ["itemListElement"] = breadcrumbs.Select((crumb, i) => (object)new Dictionary<string, object?>
            {
                ["@type"] = "ListItem",
                ["position"] = i + 1,
                ["name"] = crumb.Name,
                ["item"] = crumb.Url
            }).ToArray()
        }));

    /// <summary>FAQPage from visible Q&amp;As. Only emit when the Q&amp;As are visible on the page.</summary>
    public static string FaqPage(IReadOnlyList<FaqItem> faqs) => Script(new Dictionary<string, object?>
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "FAQPage",
        ["mainEntity"] = faqs.Select(item => (object)new Dictionary<string, object?>
        {
            ["@type"] = "Question",
            ["name"] = item.Question,
            ["acceptedAnswer"] = new Dictionary<string, object?>
            {
                ["@type"] = "Answer",
                ["text"] = item.Answer
            }
        }).ToArray()
    });

    /// <summary>WebApplication for the bill checker and calculators
    /// (homepage, DISCO landings, tools hub and calculator pages).</summary>
    public static string WebApplication(string origin) => Script(new Dictionary<string, object?>
    {
        ["@context"] = "https://schema.org",
        ["@type"] = "WebApplication",
        ["name"] = "iWAPDA Bills",
        ["url"] = origin + "/",
        ["applicationCategory"] = "UtilitiesApplication",
        ["operatingSystem"] = "Any",
        ["offers"] = new Dictionary<string, object?>
        {
            ["@type"] = "Offer",
            ["price"] = "0",
            ["priceCurrency"] = "PKR"
        },
        ["description"] = "Check Pakistan electricity duplicate bills online for every distribution company, free, by 14-digit reference number — plus bill, tariff, solar and meter-reading calculators."
    });

    /// <summary>Article for a guide / blog detail page.</summary>
    public static string Article(string url, string headline, string description, DateTime publishedAt) =>
        Script(new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Article",
            ["headline"] = headline,
            ["description"] = description,
            ["url"] = url,
            ["datePublished"] = publishedAt.ToString("yyyy-MM-dd"),
            ["author"] = new Dictionary<string, object?>
            {
                ["@type"] = "Organization",
                ["name"] = "iWAPDA Bills"
            },
            ["publisher"] = new Dictionary<string, object?>
            {
                ["@type"] = "Organization",
                ["name"] = "iWAPDA Bills"
            }
        });
}
