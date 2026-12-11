using Microsoft.AspNetCore.Mvc;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class InfoController : Controller
{
    private readonly ContentSettingsService _content;

    public InfoController(ContentSettingsService content)
    {
        _content = content;
    }

    // /find-number served the identical page as /how-to-check-bill (same
    // view, same H1, same description). It now 301-redirects to the
    // canonical page and is out of the sitemap.
    [HttpGet("/find-number")]
    public IActionResult FindNumber() => RedirectPermanent("/how-to-check-bill");

    [HttpGet("/resources")]
    public IActionResult Resources()
    {
        ViewData["Title"] = "Electricity Bill Resources Pakistan | WAPDA Bills";
        ViewData["Description"] = "Bill check, reference-number help, company coverage, FAQs, offices, and guides for Pakistan distribution companies.";
        ViewData["Keywords"] = "electricity bill resources, LESCO, MEPCO, FESCO, IESCO, PESCO, QESCO";
        SetPageJsonLd("Electricity Bill Resources Pakistan", (string)ViewData["Description"]!);
        return View(SiteContent.Resources);
    }

    [HttpGet("/faqs")]
    public IActionResult Faqs()
    {
        ViewData["Title"] = "Electricity Bill FAQs Pakistan | WAPDA Bills";
        ViewData["Description"] = "Answers on reference numbers, the U and R code, K-Electric, duplicate bills, payment and distribution company offices — electricity bill FAQs.";
        ViewData["Keywords"] = "electricity bill FAQ, duplicate bill, reference number, WAPDA bill";
        // FAQPage JSON-LD from the same 8 Q&As shown on the page (the
        // admin-editable list), so the schema updates when the content changes.
        var faqs = _content.Faqs();
        ViewData["JsonLd"] = JsonLd.FaqPage(faqs);
        return View(faqs);
    }

    [HttpGet("/offices")]
    public IActionResult Offices()
    {
        ViewData["Title"] = "Electricity Distribution Company Offices | WAPDA Bills";
        ViewData["Description"] = "Headquarters city and service area for LESCO, GEPCO, FESCO, IESCO, MEPCO, PESCO, HAZECO, HESCO, SEPCO, QESCO, TESCO, and K-Electric.";
        ViewData["Keywords"] = "LESCO office, MEPCO office, IESCO office, FESCO office, electricity company headquarters";
        SetPageJsonLd("Electricity Distribution Company Offices", (string)ViewData["Description"]!);
        return View(DiscoCatalog.All);
    }

    /// <summary>WebPage + BreadcrumbList JSON-LD for this page (Home → page).</summary>
    private void SetPageJsonLd(string name, string description)
    {
        var url = SiteUrl.Canonical(Request);
        var origin = SiteUrl.Origin(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, name, description,
            [("Home", origin + "/"), (name, url)]);
    }
}
