using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class SitemapController : Controller
{
    private readonly AppDbContext _db;

    public SitemapController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Index()
    {
        // Origin is https for any public host (SiteUrl), so the sitemap never
        // submits the http:// variant the app sees behind the proxy.
        var origin = SiteUrl.Origin(Request);
        // AB-09: built-in pages switched Inactive in Admin 404 on the
        // front end, so they must not be submitted in the sitemap.
        var inactive = (await _db.ContentSettings.AsNoTracking()
            .Where(s => s.Group == ContentSettingsService.CmsPageGroup
                        && s.Key.EndsWith(".active")
                        && s.Value == "false")
            .Select(s => s.Key)
            .ToListAsync())
            .Select(key => key[..^".active".Length])
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries = SiteNav.AllPublicPaths()
            .Where(path => !inactive.Contains(ContentSettingsService.NormalizePageUrl(path)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => (Loc: origin + path, LastMod: (string?)"2026-12-22"))
            .ToList();
        // AB-18: server-rendered Urdu pages are indexable, list them too.
        entries.AddRange(UrduPages.AllPaths
            .Where(path => !inactive.Contains(ContentSettingsService.NormalizePageUrl(path)))
            .Select(path => (Loc: origin + path, LastMod: (string?)"2026-12-22")));
        var posts = await _db.BlogPosts
            .Where(post => post.IsPublished)
            .Select(post => new { post.Slug, post.UpdatedAt })
            .ToListAsync();
        entries.AddRange(posts.Select(post =>
            (Loc: origin + "/guides/" + post.Slug, LastMod: (string?)post.UpdatedAt.ToString("yyyy-MM-dd"))));
        // AB-09: active CMS custom pages (/{slug}) with honest lastmod.
        var custom = await _db.CmsCustomPages.AsNoTracking()
            .Where(page => page.IsActive)
            .Select(page => new { page.Slug, page.UpdatedAt })
            .ToListAsync();
        entries.AddRange(custom.Select(page =>
            (Loc: origin + "/" + page.Slug, LastMod: (string?)page.UpdatedAt.ToString("yyyy-MM-dd"))));
        // NOTE: careers pages were removed from the site entirely
        // (2026-12-11), so there is nothing careers-related to list here.

        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        var document = new XDocument(
            new XElement(ns + "urlset",
                entries.DistinctBy(entry => entry.Loc, StringComparer.OrdinalIgnoreCase)
                    .Select(entry => new XElement(ns + "url",
                        new XElement(ns + "loc", entry.Loc),
                        entry.LastMod is null
                            ? null
                            : new XElement(ns + "lastmod", entry.LastMod)))));
        return Content(document.ToString(), "application/xml", Encoding.UTF8);
    }

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        var origin = SiteUrl.Origin(Request);
        // Live site: everything public is crawlable/indexable. Only the
        // private areas are disallowed: /admin/ (login/panel), /Bill/
        // (personal bill URLs, also noindexed) and /api/.
        // AB-25: robots paths are case-sensitive and the canonical bill
        // URL is lowercase (CanonicalRedirectMiddleware), so both cases
        // are disallowed; /admin and /api without trailing slash too
        // ($ = exact end, so a future /admin-guide slug stays crawlable).
        var text = $"User-agent: *{Environment.NewLine}Allow: /{Environment.NewLine}" +
            $"Disallow: /admin${Environment.NewLine}Disallow: /admin/{Environment.NewLine}" +
            $"Disallow: /bill/{Environment.NewLine}Disallow: /Bill/{Environment.NewLine}" +
            $"Disallow: /api${Environment.NewLine}Disallow: /api/{Environment.NewLine}" +
            $"Sitemap: {origin}/sitemap.xml{Environment.NewLine}";
        return Content(text, "text/plain", Encoding.UTF8);
    }
}
