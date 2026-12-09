using Microsoft.EntityFrameworkCore;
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
    private readonly AppDbContext _db;
    private Dictionary<string, string>? _values;

    public ContentSettingsService(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>One editable string; <paramref name="fallback"/> is today's text.</summary>
    public string Get(string group, string key, string fallback)
    {
        if (Values.TryGetValue(group + "\n" + key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return fallback;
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
            Get("sections", "how.step3.text", "Type your reference number or consumer ID into the input field and click Check Bill.")),
        new ContentStep(
            Get("sections", "how.step4.title", "View or print"),
            Get("sections", "how.step4.text", "View, print, or save your official duplicate bill from the result page.")),
    };

    public IReadOnlyList<ContentToolCard> ToolCards() => new[]
    {
        new ContentToolCard(
            Get("sections", "tools.1.title", "Bill Estimator / Calculator"),
            Get("sections", "tools.1.text", "Estimate your monthly bill from consumed units, then open the live duplicate for the exact payable amount."),
            Get("sections", "tools.1.cta", "Estimate my bill →")),
        new ContentToolCard(
            Get("sections", "tools.2.title", "Peak Hours Timings Chart"),
            Get("sections", "tools.2.text", "Peak vs off-peak timing guidance for time-of-use meters across Pakistan DISCOs."),
            Get("sections", "tools.2.cta", "See timings →")),
        new ContentToolCard(
            Get("sections", "tools.3.title", "Latest NEPRA Unit Rates (Tariff)"),
            Get("sections", "tools.3.text", "Overview of electricity slab pricing. Always verify payable amounts on your official bill."),
            Get("sections", "tools.3.cta", "View tariff →")),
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
        new ContentStep("Customer ID", "Some bills show a shorter customer ID above the reference number. Switch the search to Customer ID if that is the number you have."),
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
        var fallback = slug is null ? "/img/tools/bill-checker.png" : $"/img/tools/{slug}.png";
        return key is null ? fallback : Get("providers", key, fallback);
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

    private Dictionary<string, string> Values => _values ??= _db.ContentSettings
        .AsNoTracking()
        .ToDictionary(
            setting => setting.Group + "\n" + setting.Key,
            setting => setting.Value,
            StringComparer.Ordinal);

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
