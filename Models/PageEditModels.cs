using WapdaBill.Services;

namespace WapdaBill.Models;

/// <summary>One page on the simple Admin → Pages form: a DISCO bill page, a
/// tool page, the homepage, a hub page, a region page, or a guide. DISCO and tool pages
/// have the six-field form — Title, Meta description, Page name, Page URL
/// (read-only), Hero section image, Body — which writes to the
/// ContentSettings keys the page already reads (plus the new seo.title /
/// seo.description / hero keys for DISCO pages, whose titles were hardcoded
/// in DiscoSeo). A blank value means "use the shipped text", so clearing a
/// field reverts the page to today's wording. Homepage, hub, region and guide pages
/// have no six-field form (HasFields = false) — they only get the FAQs
/// section at the bottom. Every page, including one created later, gets the
/// FAQs section automatically, because the list below is generated from the
/// site nav and the database, not hardcoded.</summary>
public sealed record PageDef(
    string Kind,         // "disco", "tool", "home", "hub", "region" or "guide"
    string Id,           // disco code (lesco..qesco, ke, ajked), tool slug, hub slug, or guide slug
    string DisplayName,  // e.g. "LESCO" / "Meter Reading Calculator"
    string Url,          // page URL (read-only in the form)
    string Group,        // ContentSettings group ("" when the page has no 6-field form)
    string TitleKey,     // SEO title key
    string MetaKey,      // meta description key
    string PageNameKey,  // display-name (H1) key
    string HeroKey,      // hero image path key
    string BodyKey,      // body/article key
    bool HasFields = true);

/// <summary>The simple per-page admin form: the six fields Saad asked for
/// (when the page has them), plus the FAQs section at the bottom. Page URL
/// is shown read-only (routes are code, not content). HeroImage is the
/// current hero image path (empty when none is set).</summary>
public class PageEditForm
{
    public string Kind { get; set; } = "";

    public string Id { get; set; } = "";
    public string Lang { get; set; } = "en";

    public string DisplayName { get; set; } = "";

    public string Url { get; set; } = "";

    /* Blank means "use the shipped text", so these must be nullable: a
       non-nullable string gets implicit [Required] validation and the save
       fails whenever a field is left blank (the bug Saad hit — the form
       promises blank = shipped text, but blank made the whole save fail).
       The action null-coalesces these to "" before saving. */
    public string? Title { get; set; }

    public string? MetaDescription { get; set; }

    public string? PageName { get; set; }

    public string? HeroImage { get; set; }

    /// <summary>Alt text for the hero image (what the image shows, for Google
    /// and screen readers). Stored beside the image path.</summary>
    public string? HeroAlt { get; set; }

    public string? Body { get; set; }

    // -- Dogzora-exact CMS fields (Saad 2026-12-16). Description1 is Body
    // above (the existing article key for DISCO/tool pages, the cmspage
    // desc1 key for every other page); the rest are stored per page URL in
    // ContentSettings group "cmspage" and rendered by _CmsExtraSections /
    // SeoFilter only when filled — empty means the front page is unchanged.
    public string? PageHeading { get; set; }
    public string? MetaKeywords { get; set; }
    public string? PageSchema { get; set; }
    public DateTime? PublishedAt { get; set; }
    public int? ReadMinutes { get; set; }
    public string? Description2 { get; set; }
    public string? Description3 { get; set; }
    public string? InfoOne { get; set; }
    public string? InfoTwo { get; set; }
    public bool IsActive { get; set; } = true;
    public string PageType { get; set; } = "";
    /// <summary>True for pages created with Create New Page (CmsCustomPages table).</summary>
    public bool IsCustom { get; set; }

    /// <summary>Shipped (default) text for Title / Meta / Page name. Shown
    /// greyed under an empty field so the team sees exactly what runs live
    /// when the field is left blank (issue 3).</summary>
    public string TitleFallback { get; set; } = "";

    public string MetaFallback { get; set; } = "";

    public string PageNameFallback { get; set; } = "";

    /// <summary>Undo snapshot of the last save of this page's fields.</summary>
    public UndoSnapshot? Undo { get; set; }

    /// <summary>Undo snapshot of the last FAQ save for this page.</summary>
    public UndoSnapshot? FaqUndo { get; set; }

    /// <summary>False for pages with no 6-field content form (homepage, hubs, guides) — they only get the FAQs section.</summary>
    public bool HasFields { get; set; } = true;

    /// <summary>This page's FAQs, edited in the FAQs section at the bottom of the form.</summary>
    public List<FaqItem> Faqs { get; set; } = new();

    /// <summary>Region card images, only for the Regions hub page
    /// (Admin → Pages → Regions); empty on every other page, so the
    /// "Region card images" section renders only there.</summary>
    public List<RegionCardImageItem> RegionCardImages { get; set; } = new();
    /// <summary>Home section images (How to Check, Understand/Taxes,
    /// Reference Number Help) — only on the Homepage edit screen.</summary>
    public List<RegionCardImageItem> HomeSectionImages { get; set; } = new();

    /// <summary>This page's own section fields (hero text, cards, labels…)
    /// edited in the same screen — there is no separate Site Content.</summary>
    public List<SectionFieldForm> SectionFields { get; set; } = new();
    public string SectionsTitle { get; set; } = "";
}

/// <summary>One region card's image in the Admin → Pages → Regions form:
/// the effective image (uploaded, or the shipped default) and whether a
/// custom upload is set (only then is "Remove" offered).</summary>
public sealed record RegionCardImageItem(string Slug, string Name, string Image, bool HasCustom, string AltText = "");

/// <summary>One section field of a page, edited inside that page's own CMS
/// edit screen (Saad 2026-12-16: no separate Site Content screen — Home
/// manages home sections, a DISCO page manages its company fields, etc.).
/// Group/Key are the existing ContentSettings coordinates, so the front
/// end reads exactly the same rows as before.</summary>
public class SectionFieldForm
{
    public string Group { get; set; } = "";
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Value { get; set; } = "";
    public bool Multiline { get; set; }
    public int Rows { get; set; } = 3;
    public bool RichText { get; set; }
    public string? Hint { get; set; }
}
