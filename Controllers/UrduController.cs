using Microsoft.AspNetCore.Mvc;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

/// <summary>Server-rendered Urdu pages under /ur (AB-18).</summary>
public class UrduController : Controller
{
    [HttpGet("/ur")]
    [HttpGet("/ur/how-to-check-bill")]
    [HttpGet("/ur/lesco-bill")]
    [HttpGet("/ur/mepco-bill")]
    [HttpGet("/ur/iesco-bill")]
    [HttpGet("/ur/fesco-bill")]
    [HttpGet("/ur/gepco-bill")]
    [HttpGet("/ur/pesco-bill")]
    [HttpGet("/ur/hazeco-bill")]
    [HttpGet("/ur/tesco-bill")]
    [HttpGet("/ur/hesco-bill")]
    [HttpGet("/ur/sepco-bill")]
    [HttpGet("/ur/qesco-bill")]
    [HttpGet("/ur/kelectric-bill")]
    [HttpGet("/ur/ajked-bill")]
    public IActionResult Page()
    {
        var page = UrduPages.Find(Request.Path.Value ?? "/ur");
        if (page is null)
        {
            return NotFound();
        }

        ViewData["Title"] = page.Title;
        ViewData["Description"] = page.Description;
        ViewData["Lang"] = "ur";
        ViewData["HreflangEn"] = SiteUrl.CanonicalOrigin + page.EnglishPath;
        ViewData["HreflangUr"] = SiteUrl.CanonicalOrigin + page.Path;
        var origin = SiteUrl.Origin(Request);
        var url = SiteUrl.Canonical(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, page.H1, page.Description,
            [("ہوم", origin + "/ur"), (page.H1, url)])
            + JsonLd.FaqPage(page.Faqs);
        return View(page);
    }
}
