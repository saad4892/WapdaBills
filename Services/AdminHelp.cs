namespace WapdaBill.Services;

/// <summary>
/// Admin usability helpers (Saad 2026-12-12): which Site content fields are
/// duplicates of a canonical editing place elsewhere (issue 1), which admin
/// menu labels are locked (issue 15), Roman Urdu help lines for hard English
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
        "brand" => "Admin menu ke naam (Desk, Pages, Site content, Guides, Tool images, Homepage Google Title, Log out) <strong>fixed</strong> hain — training walay naam badalne se team confuse hogi, is liye wo yahan se nahi badalte.",
        "providers" => "DISCO ka <strong>article</strong> aur <strong>page ka naam</strong> yahan se hata diya hai — wo ab sirf <a href=\"/admin/pages\">Admin → Pages</a> mein edit hota hai (DISCO page kholo). Yahan sirf company ki maloomat (naam, coverage, head office) aur menu ke naam rehte hain.",
        "sections" => "Homepage ke <strong>FAQs</strong> yahan se hata diye hain — wo ab sirf <a href=\"/admin/pages/edit/home/home\">Admin → Pages → Homepage</a> ke neeche walay FAQs section mein edit hote hain.",
        _ when ToolGroups.Contains(group) =>
            "Is tool ka <strong>Google title, Google description, page ka naam, article aur FAQs</strong> yahan se hata diye hain — wo ab sirf <a href=\"/admin/pages\">Admin → Pages</a> mein edit hote hain (tool page kholo). Yahan baaki text aur calculator ke numbers rehte hain.",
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

    /// <summary>One-line Roman Urdu help for a Site content field, or null.</summary>
    public static string? UrduHelp(string group, string key)
    {
        if (key.Contains("eyebrow", StringComparison.OrdinalIgnoreCase))
        {
            return "Chhota label jo bari heading ke upar dikhta hai. Example: “Free duplicate bill checker”.";
        }

        if (key == "seo.title" || key.EndsWith(".seo.title", StringComparison.Ordinal))
        {
            return "Google title — search result aur browser tab mein dikhta hai. 60 characters tak rakho.";
        }

        if (key == "description" || key.Contains("meta", StringComparison.OrdinalIgnoreCase))
        {
            return "Google description — search result mein title ke neeche dikhti hai. 150 characters tak rakho.";
        }

        if (key.StartsWith("contact.email", StringComparison.Ordinal))
        {
            return "Contact page par ye email address dikhega. Asal email mil jaye to yahan badal do, page khud update ho jayega.";
        }

        if (key.Contains("coverage", StringComparison.OrdinalIgnoreCase))
        {
            return "Wo sheher aur ilaqay jahan ye company bijli deti hai. Example: “Lahore, Kasur, Okara”.";
        }

        if (key.Contains("headquarters", StringComparison.OrdinalIgnoreCase))
        {
            return "Company ka head office kis sheher mein hai.";
        }

        if (key.Contains("lastchecked", StringComparison.OrdinalIgnoreCase))
        {
            return "Ye tareekh page par “Last checked” likh kar dikhti hai. Jab maloomat check karo, tareekh update kar do.";
        }

        if (key.StartsWith("nav.", StringComparison.Ordinal)
            && key.EndsWith(".title", StringComparison.Ordinal))
        {
            return "Upar walay menu mein dikhne wala naam. Page ki bari heading Admin → Pages mein badalti hai.";
        }

        if (key.Contains("placeholder", StringComparison.OrdinalIgnoreCase))
        {
            return "Khali box ke andar halka sa example text jo visitor ko guide karta hai.";
        }

        if (key.Contains("lead", StringComparison.OrdinalIgnoreCase))
        {
            return "Heading ke neeche wala chhota paragraph jo page ka taaruf karata hai.";
        }

        if (key == "title" || key.EndsWith(".h1", StringComparison.Ordinal)
            || key.EndsWith("heading", StringComparison.OrdinalIgnoreCase))
        {
            return "Page ya section ki bari heading jo sab se upar dikhti hai.";
        }

        if (key.StartsWith("watts.", StringComparison.Ordinal)
            || key.StartsWith("generation.", StringComparison.Ordinal)
            || key.StartsWith("export.", StringComparison.Ordinal)
            || key.StartsWith("cost.", StringComparison.Ordinal)
            || key.StartsWith("grace.", StringComparison.Ordinal)
            || key.StartsWith("rate.", StringComparison.Ordinal))
        {
            return "Calculator ka number — ye badalne se hisaab khud badal jayega. Soch kar badlo.";
        }

        if (key.StartsWith("footer.", StringComparison.Ordinal))
        {
            return "Page ke sab se neeche walay hisse (footer) mein dikhta hai.";
        }

        if (key.StartsWith("legal.", StringComparison.Ordinal))
        {
            return "Legal page (About / Privacy / Terms) ka text hai.";
        }

        if (key.StartsWith("faq.", StringComparison.Ordinal))
        {
            return key.EndsWith(".q", StringComparison.Ordinal)
                ? "Sawal jo FAQs page par dikhta hai."
                : "Is sawal ka jawab jo FAQs page par dikhta hai.";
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
