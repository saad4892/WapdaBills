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
        ViewData["Title"] = "Electricity Bill Resources Pakistan | Apna Bills";
        ViewData["Description"] = "Bill check, reference-number help, company coverage, FAQs, offices, and guides for Pakistan distribution companies.";
        ViewData["Keywords"] = "electricity bill resources, LESCO, MEPCO, FESCO, IESCO, PESCO, QESCO";
        SetPageJsonLd("Electricity Bill Resources Pakistan", (string)ViewData["Description"]!);
        return View(SiteContent.Resources);
    }

    [HttpGet("/faqs")]
    public IActionResult Faqs()
    {
        ViewData["Title"] = "Electricity Bill FAQs Pakistan | Apna Bills";
        ViewData["Description"] = "Answers on reference numbers, the U and R code, K-Electric, duplicate bills, payment and distribution company offices — electricity bill FAQs.";
        ViewData["Keywords"] = "electricity bill FAQ, duplicate bill, reference number, WAPDA bill";
        // FAQPage JSON-LD from the same 8 Q&As shown on the page (the
        // admin-editable list), so the schema updates when the content changes.
        var faqs = _content.Faqs();
        var origin = SiteUrl.Origin(Request);
        var url = SiteUrl.Canonical(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, "Electricity Bill FAQs Pakistan",
            (string)ViewData["Description"]!,
            [("Home", origin + "/"), ("Electricity Bill FAQs Pakistan", url)])
            + JsonLd.FaqPage(faqs);
        return View(faqs);
    }

    [HttpGet("/offices")]
    public IActionResult Offices()
    {
        ViewData["Title"] = "Electricity Distribution Company Offices | Apna Bills";
        ViewData["Description"] = "Headquarters city and service area for LESCO, GEPCO, FESCO, IESCO, MEPCO, PESCO, HAZECO, HESCO, SEPCO, QESCO, TESCO, and K-Electric.";
        ViewData["Keywords"] = "LESCO office, MEPCO office, IESCO office, FESCO office, electricity company headquarters";
        SetPageJsonLd("Electricity Distribution Company Offices", (string)ViewData["Description"]!);
        ViewData["ShowHeadquarters"] = true;
        return View(DiscoCatalog.All);
    }

    [HttpGet("/regions")]
    public IActionResult Regions()
    {
        ViewData["Title"] = "Electricity Bills by Region | Apna Bills";
        ViewData["Description"] = "Find your electricity distribution company by region: Punjab, Sindh, Khyber Pakhtunkhwa, Balochistan, and Kashmir & GB.";
        ViewData["Keywords"] = "Punjab electricity bill, Sindh electricity bill, KPK electricity bill, Balochistan electricity bill, Kashmir electricity bill";
        SetPageJsonLd("Electricity Bills by Region", (string)ViewData["Description"]!);
        return View(SiteNav.RegionLandings);
    }

    [HttpGet("/support")]
    public IActionResult Support()
    {
        ViewData["Title"] = "Support | Apna Bills";
        ViewData["Description"] = "Help with your electricity bill: frequently asked questions, helpline numbers, contact us, and how to find your reference number.";
        ViewData["Keywords"] = "WAPDA bill help, electricity bill support, DISCO helpline, bill complaint";
        SetPageJsonLd("Support", (string)ViewData["Description"]!);
        return View();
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
