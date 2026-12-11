namespace WapdaBill.Models;

/// <summary>One page on the simple Admin → Pages form: a DISCO bill page or a
/// tool page. The form has exactly six fields — Title, Meta description,
/// Page name, Page URL (read-only), Hero section image, Body — and writes
/// them to the ContentSettings keys the page already reads (plus the new
/// seo.title / seo.description / hero keys for DISCO pages, whose titles
/// were hardcoded in DiscoSeo). A blank value means "use the shipped text",
/// so clearing a field reverts the page to today's wording.</summary>
public sealed record PageDef(
    string Kind,         // "disco" or "tool"
    string Id,           // disco code (lesco..qesco, ke, ajked) or tool slug
    string DisplayName,  // e.g. "LESCO" / "Meter Reading Calculator"
    string Url,          // page URL (read-only in the form)
    string Group,        // ContentSettings group
    string TitleKey,     // SEO title key
    string MetaKey,      // meta description key
    string PageNameKey,  // display-name (H1) key
    string HeroKey,      // hero image path key
    string BodyKey);     // body/article key

/// <summary>The simple per-page admin form: exactly the six fields Saad
/// asked for. Page URL is shown read-only (routes are code, not content).
/// HeroImage is the current hero image path (empty when none is set).</summary>
public class PageEditForm
{
    public string Kind { get; set; } = "";

    public string Id { get; set; } = "";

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

    public string? Body { get; set; }
}
