namespace WapdaBill.Models;

/// <summary>One uploaded image file on the server (Admin → Media).
/// The file lives under wwwroot/uploads (older uploads: wwwroot/media);
/// the database only ever stores its URL.</summary>
public sealed record MediaFileItem(string Url, string Name, long Size, DateTime ModifiedUtc, bool IsLegacy, string AltText = "");

/// <summary>One row of the CMS Pages data table (Dogzora listing):
/// Page Name | Page Heading | Type | URL | Status | FAQs | Updated | Actions.</summary>
public sealed record CmsPageRow(
    string Kind, string Id, string PageName, string PageHeading, string PageType,
    string Url, bool IsActive, int FaqCount, DateTime? UpdatedAt, bool IsCustom);
