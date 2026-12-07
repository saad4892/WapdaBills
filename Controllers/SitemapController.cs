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
        var entries = SiteNav.AllPublicPaths()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => (Loc: origin + path, LastMod: (string?)null))
            .ToList();
        var posts = await _db.BlogPosts
            .Where(post => post.IsPublished)
            .Select(post => new { post.Slug, post.UpdatedAt })
            .ToListAsync();
        entries.AddRange(posts.Select(post =>
            (Loc: origin + "/guides/" + post.Slug, LastMod: (string?)post.UpdatedAt.ToString("yyyy-MM-dd"))));
        // NOTE: /careers/* is intentionally NOT in the sitemap — careers
        // pages are noindexed (off-topic for this site) but stay live for
        // readers of the fake-job-fee guide.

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
        // /Bill/ and /api/ are disallowed: personal bill URLs must never be
        // crawled (they are also noindexed). /admin/ is disallowed as well.
        // No Disallow for the rest: crawlers must be able to fetch pages to
        // see their noindex signals while this is a test domain.
        var text = $"User-agent: *{Environment.NewLine}Allow: /{Environment.NewLine}" +
            $"Disallow: /admin/{Environment.NewLine}Disallow: /Bill/{Environment.NewLine}Disallow: /api/{Environment.NewLine}" +
            $"Sitemap: {origin}/sitemap.xml{Environment.NewLine}";
        return Content(text, "text/plain", Encoding.UTF8);
    }
}
