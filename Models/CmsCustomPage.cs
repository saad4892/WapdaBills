namespace WapdaBill.Models;

/// <summary>A CMS page created from Admin → CMS Pages → Create New Page
/// (Dogzora-style, Saad 2026-12-16). Built-in pages (DISCO/tool/hub/region/
/// guide/home) stay code-routed and keep their content in ContentSettings;
/// pages created here live in this table and are served at /{Slug} by
/// CmsPageController. Additive table only — created with CREATE TABLE IF
/// NOT EXISTS at startup, existing data is never touched.</summary>
public class CmsCustomPage
{
    public int Id { get; set; }
    public string PageName { get; set; } = "";
    public string Slug { get; set; } = "";
    public string PageHeading { get; set; } = "";
    public string PageType { get; set; } = "Custom";
    public bool IsActive { get; set; } = true;
    public string? PageImage { get; set; }
    public string? PageImageAlt { get; set; }
    public string MetaTitle { get; set; } = "";
    public string MetaKeywords { get; set; } = "";
    public string MetaDescription { get; set; } = "";
    public string PageSchema { get; set; } = "";
    public DateTime? PublishedAt { get; set; }
    public int? ReadMinutes { get; set; }
    public string Description1 { get; set; } = "";
    public string Description2 { get; set; } = "";
    public string Description3 { get; set; } = "";
    public string InfoOne { get; set; } = "";
    public string InfoTwo { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
