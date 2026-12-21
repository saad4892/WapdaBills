namespace WapdaBill.Services;

/// <summary>
/// Admin usability helpers (Saad 2026-12-12): which Site content fields are
/// duplicates of a canonical editing place elsewhere (issue 1), which admin
/// menu labels are locked (issue 15), plain-English help lines for hard English
/// field names (issue 4), character-counter guides (issue 5), and the
/// front-end preview URL per Site content group (issue 9).
///
/// Hidden fields keep their stored data untouched — they are simply not
/// rendered as inputs, because the same value is edited in one canonical
/// place (usually Admin → Pages, which writes the very same
/// ContentSettings key). A summary note at the top of the form tells the
/// team where those things live now.
/// </summary>
public static class AdminHelp
{
    private static readonly HashSet<string> ToolGroups = new(StringComparer.OrdinalIgnoreCase)
    {
        "tools.bill", "tools.peak", "tools.tariff", "tools.appliance", "tools.solar",
        "tools.surcharge", "tools.meter", "tools.finder", "tools.load",
        "tools.reference", "tools.compare",
    };

    /// <summary>True when this Site content field must not render as an input
    /// because it is edited in its one canonical place instead.</summary>
    public static bool IsHiddenField(string group, string key)
    {
        // Issue 15: admin menu names are fixed in code.
        if (group == "brand" && key.StartsWith("adminstrip.", StringComparison.Ordinal))
        {
            return true;
        }

        // Header/brand card at the top of the Brand screen is the one
        // place for site name, tagline, logo and logo alt text.
        if (group == "brand" && key is "name" or "tagline" or "logo" or "logo.alt")
        {
            return true;
        }

        // Issue 1: DISCO article + page name live in Admin → Pages (same keys).
        if (group == "providers")
        {
            if (key.StartsWith("disco.", StringComparison.Ordinal)
                && key.EndsWith(".body", StringComparison.Ordinal)
                && key != "disco.ajk.body") // AJKED intro paragraph, not the article
            {
                return true;
            }

            if (key.StartsWith("nav.disco.", StringComparison.Ordinal)
                && key.EndsWith(".title", StringComparison.Ordinal))
            {
                return true;
            }
        }

        // Issue 1: tool Google title / description / page name / article /
        // FAQs live in Admin → Pages (same keys; page FAQs win over the
        // shipped tool FAQs once added there).
        if (ToolGroups.Contains(group))
        {
            if (key is "body" or "seo.title" or "description" or "title")
            {
                return true;
            }

            if (key.StartsWith("faq.", StringComparison.Ordinal))
            {
                return true;
            }
        }

        // Issue 1: homepage FAQs live in Admin → Pages → Homepage
        // (the pagefaqs row for "/" is what renders; these are the old
        // fallback rows).
        if (group == "sections" && key.StartsWith("homefaq.", StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }

    /// <summary>Summary box shown at the top of a Site content form when some
    /// of its fields moved to their canonical place. HTML with admin links.</summary>
    public static string? GroupMovedNote(string group) => group switch
    {
        "brand" => "Site name, tagline and logo are managed in the <strong>Header / Brand</strong> card at the top of this screen. The fields below are the remaining header, footer and shared labels.",
        "providers" => "The DISCO <strong>article</strong> and <strong>page name</strong> have been removed from here — they are now edited only in <a href=\"/admin/pages\">Admin <i class=\"fa-solid fa-arrow-right\" aria-hidden=\"true\"></i> Pages</a> (open the DISCO page). Only the company details (name, coverage, head office) and menu names stay here.",
        "sections" => "The homepage <strong>FAQs</strong> have been removed from here — they are now edited only in the FAQs section at the bottom of <a href=\"/admin/pages/edit/home/home\">Admin <i class=\"fa-solid fa-arrow-right\" aria-hidden=\"true\"></i> Pages <i class=\"fa-solid fa-arrow-right\" aria-hidden=\"true\"></i> Homepage</a>.",
        _ when ToolGroups.Contains(group) =>
            "This tool's <strong>Google title, Google description, page name, article and FAQs</strong> have been removed from here — they are now edited only in <a href=\"/admin/pages\">Admin <i class=\"fa-solid fa-arrow-right\" aria-hidden=\"true\"></i> Pages</a> (open the tool page). The remaining text and calculator numbers stay here.",
        _ => null,
    };

    /// <summary>True for Body/Article fields that get the rich text editor.</summary>
    public static bool IsRichTextField(string group, string key) =>
        (key == "body" || key.EndsWith(".body", StringComparison.Ordinal))
        && key != "disco.ajk.body"; // plain intro paragraph, renders encoded

    /// <summary>Character-counter guide length for a field, or null.</summary>
    public static int? CharLimit(string group, string key)
    {
        if (key == "seo.title" || key.EndsWith(".seo.title", StringComparison.Ordinal)
            || key == "layout.title")
        {
            return 60;
        }

        if (key == "description" || key.Contains("meta", StringComparison.OrdinalIgnoreCase)
            || key == "layout.description")
        {
            return 150;
        }

        return null;
    }

    /// <summary>One-line plain-English help for a Site content field, or null.</summary>
    public static string? FieldHelp(string group, string key)
    {
        if (key.Contains("eyebrow", StringComparison.OrdinalIgnoreCase))
        {
            return "The small label shown above the main heading. Example: “Free duplicate bill checker”.";
        }

        if (key == "seo.title" || key.EndsWith(".seo.title", StringComparison.Ordinal))
        {
            return "Google title — shown in search results and the browser tab. Keep it to 60 characters.";
        }

        if (key == "description" || key.Contains("meta", StringComparison.OrdinalIgnoreCase))
        {
            return "Google description — shown under the title in search results. Keep it to 150 characters.";
        }

        if (key.StartsWith("contact.email", StringComparison.Ordinal))
        {
            return "This email address shows on the contact page. When the real email is ready, change it here and the page updates itself.";
        }

        if (key.Contains("coverage", StringComparison.OrdinalIgnoreCase))
        {
            return "The cities and areas where this company supplies electricity. Example: “Lahore, Kasur, Okara”.";
        }

        if (key.Contains("headquarters", StringComparison.OrdinalIgnoreCase))
        {
            return "The city where the company head office is.";
        }

        if (key.Contains("lastchecked", StringComparison.OrdinalIgnoreCase))
        {
            return "This date shows on the page as “Last checked”. When you check the information, update the date.";
        }

        if (key.StartsWith("nav.", StringComparison.Ordinal)
            && key.EndsWith(".title", StringComparison.Ordinal))
        {
            return "The name shown in the top menu. The page main heading is changed in Admin, then Pages.";
        }

        if (key.Contains("placeholder", StringComparison.OrdinalIgnoreCase))
        {
            return "The light example text inside an empty box that guides the visitor.";
        }

        if (key.Contains("lead", StringComparison.OrdinalIgnoreCase))
        {
            return "The short paragraph under the heading that introduces the page.";
        }

        if (key == "title" || key.EndsWith(".h1", StringComparison.Ordinal)
            || key.EndsWith("heading", StringComparison.OrdinalIgnoreCase))
        {
            return "The main heading of the page or section, shown at the top.";
        }

        if (key.StartsWith("watts.", StringComparison.Ordinal)
            || key.StartsWith("generation.", StringComparison.Ordinal)
            || key.StartsWith("export.", StringComparison.Ordinal)
            || key.StartsWith("cost.", StringComparison.Ordinal)
            || key.StartsWith("grace.", StringComparison.Ordinal)
            || key.StartsWith("rate.", StringComparison.Ordinal))
        {
            return "A calculator number — changing it changes the calculation itself. Change it carefully.";
        }

        if (key.StartsWith("footer.", StringComparison.Ordinal))
        {
            return "Shown in the footer, at the very bottom of the page.";
        }

        if (key.StartsWith("legal.", StringComparison.Ordinal))
        {
            return "Text for a legal page (About / Privacy / Terms).";
        }

        if (key.StartsWith("faq.", StringComparison.Ordinal))
        {
            return key.EndsWith(".q", StringComparison.Ordinal)
                ? "The question shown on the FAQs page."
                : "The answer to this question, shown on the FAQs page.";
        }

        return null;
    }

    /// <summary>Front-end page a Site content group mostly controls (preview).</summary>
    public static string GroupPreviewUrl(string group) => group switch
    {
        "faqs" => "/faqs",
        "providers" => "/offices",
        "regions" => "/regions",
        "tools" or "tools.hub" => "/tools",
        "tools.bill" => "/bill-calculator",
        "tools.peak" => "/peak-hours-guide",
        "tools.tariff" => "/unit-rates-tariff",
        "tools.appliance" => "/appliance-electricity-calculator",
        "tools.solar" => "/solar-savings-calculator",
        "tools.surcharge" => "/late-payment-surcharge-calculator",
        "tools.meter" => "/meter-reading-calculator",
        "tools.finder" => "/find-your-disco",
        "tools.load" => "/sanctioned-load-calculator",
        "tools.reference" => "/reference-number-validator",
        "tools.compare" => "/bill-comparison",
        "guides" => "/guides",
        "legal" => "/about-us",
        "contact" => "/contact-us",
        _ => "/",
    };

    /// <summary>Visible (non-hidden) field count for one group / all groups.</summary>
    public static int VisibleFieldCount(ContentGroupDef group) =>
        group.Fields.Count(field => !IsHiddenField(group.Id, field.Key));

    public static int VisibleTotalFields =>
        ContentDefaults.Groups.Sum(VisibleFieldCount);
}
