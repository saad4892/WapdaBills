using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

/// <summary>Serves CMS pages created in Admin → CMS Pages → Create New Page
/// at /{slug}. Literal routes (every built-in page) win over this template;
/// an unknown or inactive slug is a normal 404.</summary>
public class CmsPageController : Controller
{
    private readonly AppDbContext _db;
    public CmsPageController(AppDbContext db) => _db = db;

    [HttpGet("/{slug}")]
    public async Task<IActionResult> Detail(string slug)
    {
        var page = await _db.CmsCustomPages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Slug == slug.ToLowerInvariant());
        if (page is null || !page.IsActive)
        {
            return NotFound();
        }

        ViewData["Title"] = string.IsNullOrWhiteSpace(page.MetaTitle) ? page.PageName : page.MetaTitle;
        if (!string.IsNullOrWhiteSpace(page.MetaDescription)) ViewData["Description"] = page.MetaDescription;
        if (!string.IsNullOrWhiteSpace(page.MetaKeywords)) ViewData["Keywords"] = page.MetaKeywords;
        var schema = ContentSettingsService.CleanSchemaJson(page.PageSchema);
        if (schema is not null) ViewData["CmsSchema"] = schema;
        return View(page);
    }
}
