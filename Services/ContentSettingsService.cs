using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using WapdaBill.Data;
using WapdaBill.Models;

namespace WapdaBill.Services;

/// <summary>A step with a title and one line of text.</summary>
public sealed record ContentStep(string Title, string Text);

/// <summary>A tool card: title, text, and button label.</summary>
public sealed record ContentToolCard(string Title, string Text, string Cta);

/// <summary>A bill-charge row: abbreviation badge, title, and text.</summary>
public sealed record ContentCharge(string Abbr, string Title, string Text);

/// <summary>
/// Reads editable site copy. Every method takes the shipped text as a
/// fallback, so a missing settings row renders exactly today's text.
/// Loaded once per request (scoped) from the ContentSettings table.
/// </summary>
public class ContentSettingsService
{
    /// <summary>AB-11: the whole ContentSettings table is one immutable
    /// snapshot in IMemoryCache (30s TTL backstop), invalidated after
    /// every successful admin POST (AdminAccessFilter). Admin screens
    /// always read fresh so edit forms never show stale values.</summary>
    public const string SnapshotCacheKey = "content-settings-snapshot";

    private readonly AppDbContext _db;
    private readonly IMemoryCache? _cache;
    private readonly IHttpContextAccessor? _http;
    private Dictionary<string, string>? _values;

    public ContentSettingsService(AppDbContext db, IMemoryCache? cache = null, IHttpContextAccessor? http = null)
    {
        _db = db;
        _cache = cache;
        _http = http;
    }

    /// <summary>One editable string; <paramref name="fallback"/> is today's text.</summary>
    public string Get(string group, string key, string fallback)
    {
        if (Values.TryGetValue(group + "\n" + key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return StripArrows(value);
        }

        return StripArrows(fallback);
    }

    /// <summary>No arrow characters anywhere on the site: buttons and links
    /// render a proper SVG icon instead, so a stored label that still ends
    /// with an arrow (older CMS text) has it removed here. A spaced arrow
    /// inside a sentence becomes the word "to".</summary>
    private static string StripArrows(string text)
    {
        if (!text.Contains('\u2192') && !text.Contains('\u2190')
            && !text.Contains("&rarr;") && !text.Contains("&larr;"))
        {
            return text;
        }

        return text
            .Replace(" \u2192 ", " to ").Replace(" \u2190 ", " to ")
            .Replace(" &rarr; ", " to ").Replace(" &larr; ", " to ")
            .Replace(" \u2192", string.Empty).Replace("\u2192 ", string.Empty)
            .Replace(" \u2190", string.Empty).Replace("\u2190 ", string.Empty)
            .Replace(" &rarr;", string.Empty).Replace("&rarr; ", string.Empty)
            .Replace(" &larr;", string.Empty).Replace("&larr; ", string.Empty)
            .Replace("\u2192", string.Empty).Replace("\u2190", string.Empty)
            .Replace("&rarr;", string.Empty).Replace("&larr;", string.Empty)
            .Trim();
    }

    /// <summary>
    /// One editable number (invariant culture, so "8.13" parses the same on
    /// any server). Returns <paramref name="fallback"/> when the stored value
    /// is missing, blank, or not a number.
    /// </summary>
    public decimal GetDecimal(string group, string key, decimal fallback)
    {
        var raw = Get(group, key, string.Empty);
        return decimal.TryParse(raw, System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }

    /// <summary>Like <see cref="GetDecimal"/> but for whole numbers.</summary>
    public int GetInt(string group, string key, int fallback)
    {
        var raw = Get(group, key, string.Empty);
        return int.TryParse(raw, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
    }

    /// <summary>Raw stored value for one key, or null when no row exists.
    /// Unlike <see cref="Get"/> this never substitutes a fallback — the
    /// admin forms use it to tell "team wrote this" apart from "shipped
    /// text is running" (issue 3) and to snapshot values for undo.</summary>
    public string? Stored(string group, string key) =>
        Values.TryGetValue(group + "\n" + key, out var value) ? value : null;

    /// <summary>All stored values for one group (admin form), keyed by key.</summary>
    public IReadOnlyDictionary<string, string> GetGroup(string group)
    {
        var prefix = group + "\n";
        return Values
            .Where(pair => pair.Key.StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(pair => pair.Key[prefix.Length..], pair => pair.Value, StringComparer.Ordinal);
    }

    // -- Structured lists (FAQ / resources / steps / tools / charges) ----------

    public IReadOnlyList<FaqItem> Faqs() => List(8, i => new FaqItem(
        Get("faqs", $"faq.{i}.q", SiteContent.Faqs[i - 1].Question),
        Get("faqs", $"faq.{i}.a", SiteContent.Faqs[i - 1].Answer)));

    /// <summary>ContentSettings group that stores per-page FAQs: one row per page, key = page URL path, value = JSON array of { Question, Answer }.</summary>
    public const string PageFaqsGroup = "pagefaqs";

    /// <summary>FAQs the admin added for one page (Admin &rarr; Pages &rarr; FAQs section). Empty when none were added — no shipped content is published.</summary>
    public IReadOnlyList<FaqItem> PageFaqs(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return Array.Empty<FaqItem>();
        }

        var raw = Get(PageFaqsGroup, NormalizePageUrl(url), string.Empty);
        return ParsePageFaqsJson(raw);
    }

    /// <summary>Admin FAQs for a page when any exist, otherwise the shipped fallback (e.g. a DISCO's SEO FAQs or a tool's shipped FAQs).</summary>
    public IReadOnlyList<FaqItem> PageFaqsUrdu(string url) =>
        string.IsNullOrWhiteSpace(url) ? Array.Empty<FaqItem>()
        : ParsePageFaqsJson(Get(PageFaqsGroup, NormalizePageUrl(url) + ".ur", string.Empty));

    public IReadOnlyList<FaqItem> PageFaqs(string url, IReadOnlyList<FaqItem>? fallback)
    {
        var faqs = PageFaqs(url);
        return faqs.Count > 0 ? faqs : fallback ?? Array.Empty<FaqItem>();
    }

    /// <summary>Shipped FAQs for a tool page (the questions that tool's view used to hardcode), honoring a stored ContentSettings override. Empty for unknown groups.</summary>
    public IReadOnlyList<FaqItem> ToolFaqs(string group)
    {
        if (!SiteContent.ToolFaqs.TryGetValue(group, out var shipped))
        {
            return Array.Empty<FaqItem>();
        }

        return List(shipped.Count, i => new FaqItem(
            Get(group, $"faq.{i}.q", shipped[i - 1].Question),
            Get(group, $"faq.{i}.a", shipped[i - 1].Answer)));
    }

    /// <summary>Homepage FAQs: admin FAQs added for "/" in Admin &rarr; Pages, otherwise the homepage's existing editable FAQs.</summary>
    public IReadOnlyList<FaqItem> HomePageFaqs() => PageFaqs("/", HomeFaqs());

    /// <summary>Serializes a page's FAQ list for storage in ContentSettings ("pagefaqs" group, key = page URL).</summary>
    public static string PageFaqsToJson(IReadOnlyList<FaqItem> faqs) =>
        JsonSerializer.Serialize(faqs.Select(f => new { f.Question, f.Answer }).ToArray());

    /// <summary>Parses a stored page-FAQ JSON array. Blank, missing or malformed values are an empty list; entries without a question or an answer are skipped.</summary>
    public static IReadOnlyList<FaqItem> ParsePageFaqsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<FaqItem>();
        }

        try
        {
            var items = JsonSerializer.Deserialize<FaqItem[]>(json);
            return items is null
                ? Array.Empty<FaqItem>()
                : items.Where(f => !string.IsNullOrWhiteSpace(f.Question) && !string.IsNullOrWhiteSpace(f.Answer)).ToArray();
        }
        catch (JsonException)
        {
            return Array.Empty<FaqItem>();
        }
    }

    /// <summary>Normalizes a page URL to the FAQ storage key: the path only, lowercased, no trailing slash (except "/").</summary>
    public static string NormalizePageUrl(string url)
    {
        var path = url.Trim();
        var q = path.IndexOf('?');
        if (q >= 0)
        {
            path = path[..q];
        }

        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }

        if (path.Length > 1)
        {
            path = path.TrimEnd('/');
        }

        return path.ToLowerInvariant();
    }

    /// <summary>
    /// Parses a bulk-pasted FAQ list: blocks separated by blank lines; odd blocks
    /// are questions, even blocks are answers (a multi-line answer stays one block).
    /// A trailing question with no answer, and empty blocks, are skipped.
    /// Returns the parsed FAQs and the number of skipped blocks.
    /// </summary>
    public static (IReadOnlyList<FaqItem> Faqs, int Skipped) ParseBulkFaqs(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (Array.Empty<FaqItem>(), 0);
        }

        var lines = text.Replace("\r\n", "\n").Split('\n');
        var blocks = new List<string>();
        var current = new List<string>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                if (current.Count > 0)
                {
                    blocks.Add(string.Join("\n", current).Trim());
                    current.Clear();
                }
            }
            else
            {
                current.Add(line.Trim());
            }
        }

        if (current.Count > 0)
        {
            blocks.Add(string.Join("\n", current).Trim());
        }

        var faqs = new List<FaqItem>();
        var skipped = 0;
        for (var i = 0; i + 1 < blocks.Count; i += 2)
        {
            var question = blocks[i];
            var answer = blocks[i + 1];
            if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
            {
                skipped++;
                continue;
            }

            faqs.Add(new FaqItem(question, answer));
        }

        if (blocks.Count % 2 == 1)
        {
            skipped++; // trailing question with no answer
        }

        return (faqs, skipped);
    }

    public IReadOnlyList<FaqItem> HomeFaqs() => List(5, i => new FaqItem(
        Get("sections", $"homefaq.{i}.q", SiteContent.HomeFaqs[i - 1].Question),
        Get("sections", $"homefaq.{i}.a", SiteContent.HomeFaqs[i - 1].Answer)));

    public IReadOnlyList<ResourceLink> Resources() => List(8, i => new ResourceLink(
        Get("faqs", $"resources.{i}.title", SiteContent.Resources[i - 1].Title),
        Get("faqs", $"resources.{i}.detail", SiteContent.Resources[i - 1].Detail),
        SiteContent.Resources[i - 1].Href));

    public IReadOnlyList<ContentStep> HowSteps() => new[]
    {
        new ContentStep(
            Get("sections", "how.step1.title", "Locate your reference number"),
            Get("sections", "how.step1.text", "Find the 14-digit reference number on your previous utility bill copy (top left).")),
        new ContentStep(
            Get("sections", "how.step2.title", "Select your DISCO"),
            Get("sections", "how.step2.text", "Choose your electricity distribution company from the menu above.")),
        new ContentStep(
            Get("sections", "how.step3.title", "Enter and check"),
            Get("sections", "how.step3.text", "Type your 14-digit reference number and click Check Bill.")),
        new ContentStep(
            Get("sections", "how.step4.title", "View or print"),
            Get("sections", "how.step4.text", "View, print, or save your official duplicate bill from the result page.")),
    };

    public IReadOnlyList<ContentToolCard> ToolCards() => new[]
    {
        new ContentToolCard(
            Get("sections", "tools.1.title", "Bill Estimator / Calculator"),
            Get("sections", "tools.1.text", "Estimate your monthly bill from consumed units, then open the live duplicate for the exact payable amount."),
            Get("sections", "tools.1.cta", "Estimate my bill")),
        new ContentToolCard(
            Get("sections", "tools.2.title", "Peak Hours Timings Chart"),
            Get("sections", "tools.2.text", "Peak vs off-peak timing guidance for time-of-use meters across Pakistan DISCOs."),
            Get("sections", "tools.2.cta", "See timings")),
        new ContentToolCard(
            Get("sections", "tools.3.title", "Latest NEPRA Unit Rates (Tariff)"),
            Get("sections", "tools.3.text", "Overview of electricity slab pricing. Always verify payable amounts on your official bill."),
            Get("sections", "tools.3.cta", "View tariff")),
    };

    public IReadOnlyList<ContentCharge> Charges() => new[]
    {
        new ContentCharge("FPA", "Fuel Price Adjustment (FPA)", "A monthly adjustment that reflects changes in generation fuel costs, applied per unit as notified for the billing period."),
        new ContentCharge("NJ", "Neelum Jhelum Surcharge (NJ)", "A surcharge linked to the Neelum–Jhelum hydropower project, shown as a separate amount on many DISCO bills."),
        new ContentCharge("ED", "Electricity Duty (removed from bills July 2025)", "The federal government directed DISCOs to stop collecting electricity duty through bills from July 2025. If it still appears on a domestic bill, ask your DISCO about it."),
        new ContentCharge("TV", "TV Fee (removed July 2025)", "The Rs 35 monthly PTV/TV fee was removed from electricity bills from July 2025. If it still appears on a recent bill, it is a billing error — ask your DISCO to remove the line and adjust the amount."),
        new ContentCharge("GST", "GST / Sales Tax", "Federal or provincial sales tax applied on taxable components of the bill according to current tax rules."),
        new ContentCharge("QTR", "Quarter Tariff Adjustment (QTR)", "Periodic tariff true-ups that reconcile earlier provisional rates with NEPRA-determined adjustments for the quarter."),
    }.Select((charge, index) => new ContentCharge(
        Get("sections", $"charges.{index + 1}.abbr", charge.Abbr),
        Get("sections", $"charges.{index + 1}.title", charge.Title),
        Get("sections", $"charges.{index + 1}.text", charge.Text))).ToArray();

    public IReadOnlyList<ContentStep> FindSteps() => new[]
    {
        new ContentStep("Reference number", "Count 14 digits. Ignore spaces. Do not include the U or R in the number field."),
        new ContentStep("U or R", "Choose the letter printed after the digits. If it is unreadable, leave U selected. R is tried automatically."),
        new ContentStep("Customer ID", "Some bills show a shorter customer ID above the reference number. This checker needs the 14-digit reference number; a customer ID works on the official PITC portal."),
        new ContentStep("Company name", "Use the company printed on the same bill. A Multan number will not open under Lahore, and Karachi’s K-Electric number is not in this lookup."),
    }.Select((step, index) => new ContentStep(
        Get("faqs", $"find.step{index + 1}.title", step.Title),
        Get("faqs", $"find.step{index + 1}.text", step.Text))).ToArray();

    /// <summary>Legal sections for one document ("about", "privacy", "terms", "disclaimer").</summary>
    public IReadOnlyList<LegalSection> LegalSections(string doc, IReadOnlyList<LegalSection> fallback)
    {
        var result = new List<LegalSection>();
        for (var s = 0; s < fallback.Count; s++)
        {
            var section = fallback[s];
            var heading = Get("legal", $"legal.{doc}.s{s + 1}.heading", section.Heading);
            var paragraphs = section.Paragraphs
                .Select((paragraph, p) => Get("legal", $"legal.{doc}.s{s + 1}.p{p + 1}", paragraph))
                .ToArray();
            IReadOnlyList<string>? bullets = null;
            if (section.Bullets is { Count: > 0 })
            {
                var stored = Get("legal", $"legal.{doc}.s{s + 1}.bullets", string.Join("\n", section.Bullets));
                bullets = stored
                    .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .ToArray();
            }

            result.Add(new LegalSection(heading, paragraphs, bullets));
        }

        return result;
    }

    // -- Providers: display overrides only (codes, slugs, routing untouched) ---

    public string DiscoShortName(DiscoCompany company) =>
        Get("providers", $"disco.{company.Code}.shortname", company.ShortName);

    public string DiscoFullName(DiscoCompany company) =>
        Get("providers", $"disco.{company.Code}.fullname", company.FullName);

    public string DiscoCoverage(DiscoCompany company) =>
        Get("providers", $"disco.{company.Code}.coverage", company.Coverage);

    public string Headquarters(string code) =>
        Get("providers", $"disco.{code.ToLowerInvariant()}.headquarters", SiteContent.Headquarters(code));

    public string KeNote(DiscoCompany company) =>
        Get("providers", "disco.ke.note", company.Note ?? "");

    public string RegionLabel(RegionOption region) =>
        Get("providers", $"region.{RegionSlug(region.Key)}.label", region.Label);

    public string RegionDetail(RegionOption region) =>
        Get("providers", $"region.{RegionSlug(region.Key)}.detail", region.Detail);

    // -- Regional hubs ---------------------------------------------------------

    public string HubSlug(RegionalHub hub) =>
        string.IsNullOrWhiteSpace(hub.RegionKey) ? "kashmir-gb" : RegionSlug(hub.RegionKey);

    public string HubH1(RegionalHub hub) =>
        Get("regions", $"hub.{HubSlug(hub)}.h1", hub.H1);

    public string HubLabel(RegionalHub hub) =>
        Get("regions", $"hub.{HubSlug(hub)}.label", hub.Label);

    public IReadOnlyList<string> HubIntros(RegionalHub hub) =>
        hub.IntroParagraphs
            .Select((paragraph, i) => Get("regions", $"hub.{HubSlug(hub)}.intro.{i + 1}", paragraph))
            .ToArray();

    public IReadOnlyList<string> HubBullets(RegionalHub hub) =>
        hub.GuideBullets
            .Select((bullet, i) => Get("regions", $"hub.{HubSlug(hub)}.bullet.{i + 1}", bullet))
            .ToArray();

    // -- Navigation ------------------------------------------------------------

    public string MenuLabel(NavGroup menu) =>
        Get("brand", $"nav.menu.{menu.Id}", menu.Label);

    /// <summary>Display title for a nav/footer link, resolved from its page.</summary>
    public string NavTitle(NavLink link)
    {
        var key = NavKey(link, "title");
        return key is null ? link.Title : Get("providers", key, link.Title);
    }

    public string NavDescription(NavLink link)
    {
        var key = NavKey(link, "description");
        return key is null ? link.Description ?? "" : Get("providers", key, link.Description ?? "");
    }

    /// <summary>Tool card image, resolved from Site Content ("providers",
    /// nav.tool.&lt;slug&gt;.image) with a shipped illustration as fallback,
    /// so Admin can replace any tool image without a deploy.</summary>
    public string NavImage(NavLink link)
    {
        var slug = ToolSlug(link);
        var key = slug is null ? null : $"nav.tool.{slug}.image";
        var fallback = slug is null ? "/uploads/tools-real/bill-checker.webp" : $"/uploads/tools-real/{slug}.webp";
        if (key is null)
        {
            return fallback;
        }

        // A mismatched admin image (generator-fuel art on the bill
        // checker card) must not ship: fall back to the shipped art.
        var alt = Get("providers", $"nav.tool.{slug}.image.alt", "");
        if (slug == "bill-checker" && alt.Contains("generator", StringComparison.OrdinalIgnoreCase))
        {
            return fallback;
        }

        var stored = Get("providers", key, fallback);
        return stored.StartsWith("/img/tools/", StringComparison.OrdinalIgnoreCase) ? fallback : stored;
    }

    /// <summary>Alt text for a tool card image (Admin → Tool images).</summary>
    public string NavImageAlt(NavLink link)
    {
        // AB-20: descriptive default alt; admin-filled alt still wins.
        var slug = ToolSlug(link);
        if (slug is null)
        {
            return $"{link.Title} illustration";
        }

        var alt = Get("providers", $"nav.tool.{slug}.image.alt", $"{NavTitle(link)} illustration");
        return slug == "bill-checker" && alt.Contains("generator", StringComparison.OrdinalIgnoreCase)
            ? "Electricity Bill Checker illustration"
            : alt;
    }

    public static readonly (string Slug, string Title, string Href, string Description)[] HubGuides =
    [
        ("how-to-read-your-electricity-bill", "How to read your electricity bill", "/guides/how-to-read-your-electricity-bill", "Every line on the bill, explained."),
        ("overbilling-and-bill-correction", "Overbilling? Correct your electricity bill", "/guides/overbilling-and-bill-correction", "Check readings and raise a correction."),
        ("check-bill-without-reference-number", "Check bill without a reference number", "/guides/check-bill-without-reference-number", "Use your customer ID on the PITC portal."),
        ("which-disco-covers-your-city", "Which DISCO covers my city?", "/guides/which-disco-covers-your-city", "The full city-by-city table."),
        ("solar-net-metering-pakistan", "Solar net metering in Pakistan", "/guides/solar-net-metering-pakistan", "How net billing works after solar is installed.")
    ];

    public string GuideImage(string slug) =>
        Get("providers", $"nav.guide-card.{slug}.image", $"/uploads/guides-real/{slug}.webp");

    public string GuideImageAlt(string slug, string title) =>
        Get("providers", $"nav.guide-card.{slug}.image.alt", $"{title} photo");

    /// <summary>Region card image (Admin → Pages → Regions upload wins;
    /// a stored old animated illustration falls back to the real photo).</summary>
    public string RegionImage(RegionCards.Card card)
    {
        var stored = Get(RegionCards.Group, card.Key, card.DefaultImage);
        return stored.StartsWith("/img/regions/", StringComparison.OrdinalIgnoreCase)
            ? card.DefaultImage
            : stored;
    }

    private static string? ToolSlug(NavLink link)
    {
        var slug = link.Href.Trim('/').ToLowerInvariant();
        if (slug.Length == 0)
        {
            return "bill-checker";
        }

        return slug is "bill-calculator" or "peak-hours-guide" or "unit-rates-tariff"
            or "appliance-electricity-calculator" or "solar-savings-calculator"
            or "late-payment-surcharge-calculator" or "meter-reading-calculator"
            or "find-your-disco" or "sanctioned-load-calculator"
            or "reference-number-validator" or "bill-comparison"
            ? slug
            : null;
    }

    /// <summary>Tool slug for a tool link (or "bill-checker" for the home
    /// checker card); null when the link is not one of the 12 tools.</summary>
    public static string? ToolSlugFor(NavLink link) => ToolSlug(link);

    public string FooterColumnTitle(int index, string fallback) =>
        Get("providers", $"footer.col{index}.title", fallback);

    /// <summary>
    /// Footer link title. The "Tools &amp; Guides" column (2) uses its own
    /// titles, which differ from the header nav titles for the same pages;
    /// every other column reuses the nav title.
    /// </summary>
    public string FooterLinkTitle(int columnIndex, int linkIndex, NavLink link) =>
        columnIndex == 2
            ? Get("providers", $"footer.col2.link{linkIndex}.title", link.Title)
            : NavTitle(link);

    private static string? NavKey(NavLink link, string field)
    {
        if (!string.IsNullOrWhiteSpace(link.CompanyCode))
        {
            return $"nav.disco.{link.CompanyCode.ToLowerInvariant()}.{field}";
        }

        if (!string.IsNullOrWhiteSpace(link.RegionKey))
        {
            return $"nav.region.{RegionSlug(link.RegionKey)}.{field}";
        }

        var slug = link.Href.Trim('/').ToLowerInvariant();
        if (slug is "bill-calculator" or "peak-hours-guide" or "unit-rates-tariff"
            or "appliance-electricity-calculator" or "solar-savings-calculator"
            or "late-payment-surcharge-calculator" or "meter-reading-calculator"
            or "find-your-disco" or "sanctioned-load-calculator"
            or "reference-number-validator" or "bill-comparison")
        {
            return $"nav.tool.{slug}.{field}";
        }

        if (slug is "how-to-check-bill" or "online-bill-payment" or "complaint-helpline")
        {
            return $"nav.guide.{slug}.{field}";
        }

        if (slug is "about-us" or "contact-us" or "privacy-policy" or "terms-and-conditions" or "disclaimer")
        {
            return $"nav.legal.{slug}.{field}";
        }

        if (slug == "ajked-bill")
        {
            return $"nav.disco.ajked.{field}";
        }

        if (slug == "kashmir-gb-electricity-bills")
        {
            return $"nav.region.kashmir-gb.{field}";
        }

        return null;
    }

    private static string RegionSlug(string key) => key switch
    {
        "Punjab" => "punjab",
        "Islamabad" => "islamabad",
        "Khyber Pakhtunkhwa" => "khyber-pakhtunkhwa",
        "Sindh" => "sindh",
        "Balochistan" => "balochistan",
        _ => key.Trim().ToLowerInvariant().Replace(" ", "-", StringComparison.Ordinal),
    };


    // -- Dogzora CMS page fields (Saad 2026-12-16) -------------------------
    // Extra per-page CMS fields (meta keywords, schema, publish date, read
    // time, Description 2/3, Info One/Two, active flag) stored in group
    // "cmspage", key = normalized page URL + "." + field. Empty/missing
    // renders nothing on the front end, so pages stay exactly as shipped
    // until the admin fills a field.
    public const string CmsPageGroup = "cmspage";
    public static string CmsKey(string url, string field) => NormalizePageUrl(url) + "." + field;
    public string CmsField(string url, string field) => Stored(CmsPageGroup, CmsKey(url, field)) ?? "";
    public string CmsFieldUrdu(string url, string field) => CmsField(url, "ur." + field);
    /// <summary>Standard FAQ section image for one page (Admin -> Pages ->
    /// Page FAQs -> FAQ section image). Empty = shipped payment image.</summary>
    public string FaqImage(string url)
    {
        var img = CmsField(url, "faqimage");
        if (!string.IsNullOrWhiteSpace(img)) return img;
        // Every page/section its own real FAQ photo (Saad 2026-12-24):
        // the old shared payment.jpg on every page is gone. Shipped
        // defaults live in server uploads (/uploads/faq-real/<slug>.webp);
        // the admin FAQ-section upload above still wins per page.
        var path = NormalizePageUrl(url);
        if (path == "/") return "/img/payment.jpg";
        var slug = path.Trim('/').Split('/')[^1];
        return FaqImageSlugs.Contains(slug)
            ? $"/uploads/faq-real/{slug}.webp"
            : "/uploads/faq-real/resources.webp";
    }

    private static readonly HashSet<string> FaqImageSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "lesco-bill", "mepco-bill", "iesco-bill", "fesco-bill", "gepco-bill",
        "pesco-bill", "hazeco-bill", "tesco-bill", "kelectric-bill", "hesco-bill",
        "sepco-bill", "qesco-bill", "ajked-bill",
        "resources", "faqs", "offices", "support", "regions", "tools", "guides",
        "how-to-check-bill", "online-bill-payment", "complaint-helpline",
        "about-us", "contact-us", "privacy-policy", "terms-and-conditions", "disclaimer",
        "punjab-electricity-bills", "sindh-electricity-bills", "kpk-electricity-bills",
        "balochistan-electricity-bills", "kashmir-gb-electricity-bills",
        "how-to-read-your-electricity-bill", "protected-vs-unprotected-consumers",
        "check-bill-without-reference-number", "how-to-find-an-electricity-reference-number",
        "what-u-and-r-mean-on-a-bill", "which-disco-covers-your-city",
        "overbilling-and-bill-correction", "electricity-bill-installment-plan",
        "new-electricity-connection-pakistan", "solar-net-metering-pakistan",
        "how-to-spot-a-fake-wapda-job-fee",
        "bill-calculator", "peak-hours-guide", "unit-rates-tariff",
        "appliance-electricity-calculator", "solar-savings-calculator",
        "late-payment-surcharge-calculator", "meter-reading-calculator",
        "find-your-disco", "sanctioned-load-calculator",
        "reference-number-validator", "bill-comparison",
    };
    public string FaqImageAlt(string url, string fallback = "Hand holding a phone showing a bill payment screen, paper bills behind")
    {
        var alt = CmsField(url, "faqimage.alt");
        return string.IsNullOrWhiteSpace(alt) ? fallback : alt;
    }
    /// <summary>Standard hero right-side image for non-home/non-DISCO pages.
    /// Admin uploads it per page in Admin -> Pages -> Page Image; empty =
    /// themed built-in image for that page type.</summary>
    public string HeroImageFor(string url)
    {
        var img = CmsField(url, "hero");
        if (!string.IsNullOrWhiteSpace(img)) return img;
        var path = NormalizePageUrl(url);
        var toolGroups = new Dictionary<string,string>
        {
            ["/bill-calculator"]="tools.bill",["/peak-hours-guide"]="tools.peak",
            ["/unit-rates-tariff"]="tools.tariff",["/appliance-electricity-calculator"]="tools.appliance",
            ["/solar-savings-calculator"]="tools.solar",["/late-payment-surcharge-calculator"]="tools.surcharge",
            ["/meter-reading-calculator"]="tools.meter",["/find-your-disco"]="tools.finder",
            ["/sanctioned-load-calculator"]="tools.load",["/reference-number-validator"]="tools.reference",
            ["/bill-comparison"]="tools.compare",
        };
        if (toolGroups.TryGetValue(path, out var g))
        {
            // Each tool's own related real photo (Saad 2026-12-24), not
            // the animated illustration. Admin uploads win: the page
            // Hero Section Image (cmspage hero, checked above), then
            // the group hero, then the Admin -> Tools card image; the
            // shipped real photo in server uploads is the default.
            var stored = Stored(g, "hero");
            if (!string.IsNullOrWhiteSpace(stored)
                && !stored.StartsWith("/img/tools/", StringComparison.OrdinalIgnoreCase)) return stored;
            var slug = path.Trim('/');
            var card = Get("providers", $"nav.tool.{slug}.image", "");
            if (!string.IsNullOrWhiteSpace(card)
                && !card.StartsWith("/img/tools/", StringComparison.OrdinalIgnoreCase)) return card;
            return $"/uploads/tools-real/{slug}.webp";
        }
        // Guide pages: each guide's own real photo (Saad 2026-12-24).
        // Admin uploads win: page Hero Section Image (checked above),
        // then the Admin -> Tools guide-card upload; the shipped real
        // photo in server uploads is the default.
        if (path.StartsWith("/guides/"))
        {
            var guideSlug = path["/guides/".Length..].Trim('/');
            if (guideSlug.Length > 0 && !guideSlug.Contains('/'))
            {
                var card = Get("providers", $"nav.guide-card.{guideSlug}.image", "");
                return !string.IsNullOrWhiteSpace(card) ? card : $"/uploads/guides-real/{guideSlug}.webp";
            }
        }
        if (path == "/guides") return "/uploads/pages-real/guides.webp";
        // Region pages: real region photos (skyline.webp is a faint
        // 1.5 KB strip graphic — it looked pale/faded as a hero image
        // next to the tools/guides photos, Saad preview check 2026-12-23).
        if (path is "/regions") return "/uploads/pages-real/regions.webp";
        if (path is "/punjab-electricity-bills") return "/uploads/regions-real/punjab.webp";
        if (path is "/sindh-electricity-bills") return "/uploads/regions-real/sindh.webp";
        if (path is "/kpk-electricity-bills") return "/uploads/regions-real/kpk.webp";
        if (path is "/balochistan-electricity-bills") return "/uploads/regions-real/balochistan.webp";
        if (path is "/kashmir-gb-electricity-bills") return "/uploads/regions-real/kashmir-gb.webp";
        if (path.Contains("region") || path.EndsWith("-electricity-bills")) return "/uploads/regions-real/punjab.webp";
        // Every page its own real hero photo (Saad 2026-12-24): Contact,
        // About, legal, support etc. no longer share one image. Shipped
        // defaults in server uploads; admin Hero Section Image wins.
        var pageSlug = path.Trim('/');
        if (PageHeroSlugs.Contains(pageSlug))
            return $"/uploads/pages-real/{pageSlug}.webp";
        return "/uploads/pages-real/regions.webp";
    }
    private static readonly HashSet<string> PageHeroSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "resources", "faqs", "offices", "support", "how-to-check-bill",
        "online-bill-payment", "complaint-helpline", "about-us", "contact-us",
        "privacy-policy", "terms-and-conditions", "disclaimer", "tools",
        "guides", "regions", "assistant",
    };

    public string HeroImageAltFor(string url)
    {
        var alt = CmsField(url, "hero.alt");
        if (!string.IsNullOrWhiteSpace(alt)) return alt;
        var slug = NormalizePageUrl(url).Trim('/');
        var cardAlt = Get("providers", $"nav.tool.{slug}.image.alt", "");
        return string.IsNullOrWhiteSpace(cardAlt) ? "Electricity bill help photo" : cardAlt;
    }
    public bool CmsIsActive(string url) =>
        !string.Equals(CmsField(url, "active"), "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>Validates admin Page Schema: accepts raw JSON or a full
    /// ld+json script tag, strips every script tag, and only returns the
    /// JSON when it parses — a broken schema can never blank a page
    /// (the Dogzora privacy-page lesson).</summary>
    public static string? CleanSchemaJson(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var text = Regex.Replace(raw, "<script[^>]*>", "", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "</script\\s*>", "", RegexOptions.IgnoreCase).Trim();
        if (text.Length == 0) return null;
        try { using var doc = JsonDocument.Parse(text); return text; }
        catch (JsonException) { return null; }
    }

    private Dictionary<string, string> LoadValues() => _db.ContentSettings
        .AsNoTracking()
        .ToDictionary(
            setting => setting.Group + "\n" + setting.Key,
            setting => setting.Value,
            StringComparer.Ordinal);

    private Dictionary<string, string> Values
    {
        get
        {
            if (_values is not null) return _values;
            var isAdmin = _http?.HttpContext?.Request.Path
                .StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase) == true;
            if (_cache is null || isAdmin)
            {
                return _values = LoadValues();
            }

            return _values = _cache.GetOrCreate(SnapshotCacheKey, entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
                return LoadValues();
            })!;
        }
    }

    private static IReadOnlyList<T> List<T>(int count, Func<int, T> build)
    {
        var result = new T[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = build(i + 1);
        }

        return result;
    }
}
