using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class BlogController : Controller
{
    private readonly AppDbContext _db;

    public BlogController(AppDbContext db)
    {
        _db = db;
    }

    // Legacy /blog URLs (still linked from older CMS copy) land on the
    // guides hub / guide instead of a 404.
    [HttpGet("/blog")]
    public IActionResult BlogRedirect() => RedirectPermanent("/guides");

    [HttpGet("/blog/{slug}")]
    public IActionResult BlogPostRedirect(string slug) =>
        RedirectPermanent("/guides/" + slug);

    [HttpGet("/guides")]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Electricity Bill Guides for Pakistan | Apna Bills";
        ViewData["Description"] = "Guides for reference numbers, the U and R code, DISCO coverage, bill charges and how to avoid fake WAPDA job fees — all in one place.";
        ViewData["Keywords"] = "electricity bill guide, reference number, DISCO coverage, WAPDA jobs scam";
        var url = SiteUrl.Canonical(Request);
        var origin = SiteUrl.Origin(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, "Electricity Bill Guides for Pakistan",
            (string)ViewData["Description"]!,
            [("Home", origin + "/"), ("Electricity Bill Guides for Pakistan", url)]);
        var posts = await _db.BlogPosts
            .Where(post => post.IsPublished)
            .OrderByDescending(post => post.PublishedAt)
            .ToListAsync();
        return View(posts);
    }

    [HttpGet("/guides/{slug}")]
    public async Task<IActionResult> Detail(string slug)
    {
        var post = await _db.BlogPosts.FirstOrDefaultAsync(item => item.Slug == slug && item.IsPublished);
        if (post is null)
        {
            return NotFound();
        }

        ViewData["Title"] = post.Title;
        ViewData["Description"] = string.IsNullOrWhiteSpace(post.MetaDescription) ? post.Excerpt : post.MetaDescription;
        ViewData["Keywords"] = post.MetaKeywords;
        ViewData["OgType"] = "article";
        var origin = SiteUrl.Origin(Request);
        var url = SiteUrl.Canonical(Request);
        var image = string.IsNullOrWhiteSpace(post.ImagePath) ? null
            : post.ImagePath.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? post.ImagePath : origin + post.ImagePath;
        ViewData["JsonLd"] = JsonLd.Article(url,
            string.IsNullOrWhiteSpace(post.Heading) ? post.Title : post.Heading,
            (string)ViewData["Description"]!, post.PublishedAt, post.UpdatedAt, image)
            + JsonLd.WebPage(origin, url, post.Title, (string)ViewData["Description"]!,
                [("Home", origin + "/"), ("Guides", origin + "/guides"), (post.Title, url)]);
        // Related Guides standard cards below the FAQs (Saad 2026-12-24):
        // every other published guide.
        ViewData["DeferredRelatedGuides"] = await _db.BlogPosts
            .Where(item => item.IsPublished && item.Slug != slug)
            .OrderByDescending(item => item.PublishedAt)
            .ToListAsync();
        return View(post);
    }
}
