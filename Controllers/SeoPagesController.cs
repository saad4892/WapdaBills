using Microsoft.AspNetCore.Mvc;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class SeoPagesController : Controller
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<SeoPagesController> _logger;

    public SeoPagesController(AppDbContext db, IConfiguration config, ILogger<SeoPagesController> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
    }

    [HttpGet("/lesco-bill")]
    [HttpGet("/mepco-bill")]
    [HttpGet("/iesco-bill")]
    [HttpGet("/fesco-bill")]
    [HttpGet("/gepco-bill")]
    [HttpGet("/pesco-bill")]
    [HttpGet("/hazeco-bill")]
    [HttpGet("/tesco-bill")]
    [HttpGet("/kelectric-bill")]
    [HttpGet("/hesco-bill")]
    [HttpGet("/sepco-bill")]
    [HttpGet("/qesco-bill")]
    [HttpGet("/ajked-bill")]
    public IActionResult DiscoLanding()
    {
        var link = SiteNav.FindDiscoByPath(Request.Path);
        if (link is null)
        {
            return NotFound();
        }

        DiscoCompany? company = null;
        if (!string.IsNullOrWhiteSpace(link.CompanyCode))
        {
            company = DiscoCatalog.Find(link.CompanyCode);
        }

        // Titles/descriptions come from DiscoSeo (Phase 5 on-page plan), not
        // from the nav title: e.g. "LESCO Bill Online Check | WAPDA Bills"
        // while the H1 stays "LESCO Bill Online".
        var seo = DiscoSeo.Find(link.CompanyCode ?? (link.Href == "/ajked-bill" ? "ajked" : null));
        ViewData["Title"] = (seo?.SeoTitle ?? link.Title) + " | WAPDA Bills";
        ViewData["Description"] = seo?.SeoDescription
            ?? (company is null
                ? $"{link.Title}. {link.Description}. Check and open your electricity bill online in Pakistan."
                : $"Check {company.ShortName} ({company.FullName}) electricity bills online. Coverage: {company.Coverage}.");
        ViewData["Keywords"] = $"{link.Title}, {company?.ShortName} bill, electricity bill Pakistan, duplicate bill";
        ViewData["NavLink"] = link;
        ViewData["Company"] = company;
        ViewData["Seo"] = seo;
        ViewData["CheckerUrl"] = SiteNav.CheckerUrl(link.CompanyCode, link.RegionKey ?? company?.Regions.FirstOrDefault());
        SetPageJsonLd(seo?.SeoTitle ?? link.Title, (string)ViewData["Description"]!);
        return View("Disco");
    }

    [HttpGet("/punjab-electricity-bills")]
    [HttpGet("/sindh-electricity-bills")]
    [HttpGet("/kpk-electricity-bills")]
    [HttpGet("/balochistan-electricity-bills")]
    [HttpGet("/kashmir-gb-electricity-bills")]
    public IActionResult RegionLanding()
    {
        var link = SiteNav.FindRegionByPath(Request.Path);
        if (link is null)
        {
            return NotFound();
        }

        var hub = RegionalHubContent.FindByPath(Request.Path)
                  ?? RegionalHubContent.All.FirstOrDefault(h =>
                      string.Equals(h.RegionKey, link.RegionKey, StringComparison.OrdinalIgnoreCase));
        if (hub is null)
        {
            return NotFound();
        }

        var companies = string.IsNullOrWhiteSpace(link.RegionKey)
            ? Array.Empty<DiscoCompany>()
            : DiscoCatalog.All.Where(c => c.Regions.Contains(link.RegionKey)).ToArray();

        ViewData["Title"] = hub.MetaTitle + " | WAPDA Bills";
        ViewData["Description"] = hub.MetaDescription;
        ViewData["Keywords"] = hub.MetaKeywords;
        ViewData["NavLink"] = link;
        ViewData["Hub"] = hub;
        ViewData["Companies"] = companies;
        ViewData["Cities"] = RegionalHubContent.GetCities(companies);
        ViewData["CheckerUrl"] = SiteNav.CheckerUrl(null, link.RegionKey);
        ViewData["RelatedRegions"] = SiteNav.RegionLandings
            .Where(r => !string.Equals(r.Href, link.Href, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        SetPageJsonLd(hub.MetaTitle, hub.MetaDescription);
        return View("Region");
    }

    [HttpGet("/bill-calculator")]
    public IActionResult BillCalculator(int? units, string? category, decimal? load)
    {
        SetMeta(
            "Electricity Bill Calculator Pakistan",
            "Estimate your Pakistan electricity bill from units used, with DISCO selector, protected rates and a slab table. Verify on your duplicate bill.",
            "electricity bill calculator, unit estimator, Pakistan tariff");
        SetPageJsonLd("Electricity Bill Calculator Pakistan", (string)ViewData["Description"]!);

        // GET form: an estimate is shown only when the visitor submits units.
        // Rates are the S.R.O. 279(I)/2026 GoP-applicable table; FCA/QTA and
        // surcharges change monthly and are NOT in the estimate (page says so).
        ViewData["Units"] = units;
        ViewData["Category"] = category ?? "unprotected";
        ViewData["Load"] = load ?? 1m;
        if (units is not null)
        {
            var (result, error) = TariffRates.Estimate(units.Value, (category ?? "unprotected").ToLowerInvariant(), load ?? 1m);
            ViewData["Estimate"] = result;
            ViewData["EstimateError"] = error;
        }

        return View("Calculator");
    }

    [HttpGet("/peak-hours-guide")]
    public IActionResult PeakHours()
    {
        SetMeta(
            "Electricity Peak Hours Timing Pakistan",
            "Peak and off-peak electricity timing in Pakistan, TOU meter windows by DISCO, and how to shift load to off-peak hours to cut your bill.",
            "peak hours Pakistan, TOU timing, electricity peak hours");
        SetPageJsonLd("Electricity Peak Hours Timing Pakistan", (string)ViewData["Description"]!);
        return View("PeakHours");
    }

    [HttpGet("/unit-rates-tariff")]
    public IActionResult UnitRates()
    {
        SetMeta(
            "Per Unit Electricity Tariff Pakistan",
            "Per-unit electricity tariff slabs in Pakistan, protected vs unprotected rates and the 200-unit rule. Dated and sourced to NEPRA — verify on your bill.",
            "electricity tariff Pakistan, per unit rate, NEPRA slabs");
        SetPageJsonLd("Per Unit Electricity Tariff Pakistan", (string)ViewData["Description"]!);
        return View("Tariff");
    }

    [HttpGet("/how-to-check-bill")]
    public IActionResult HowToCheckBill()
    {
        SetMeta(
            "How to Check Electricity Bill Online",
            "Check your electricity bill online step by step: find your 14-digit reference number, open the PITC portal and download your duplicate bill.",
            "find reference number, how to check bill, 14 digit reference");
        SetPageJsonLd("How to Check Electricity Bill Online", (string)ViewData["Description"]!);
        return View("~/Views/Info/FindNumber.cshtml");
    }

    [HttpGet("/online-bill-payment")]
    public IActionResult OnlinePayment()
    {
        SetMeta(
            "Pay Electricity Bill Online in Pakistan",
            "How to pay your Pakistan electricity bill online: banks, JazzCash, Easypaisa and company portals — with receipts, timings and failed-payment help.",
            "online bill payment, LESCO payment, MEPCO payment");
        SetPageJsonLd("Pay Electricity Bill Online in Pakistan", (string)ViewData["Description"]!);
        return View("Guide", model: ("How to pay your electricity bill online", new[]
        {
            "Open your duplicate bill first so you have the correct payable amount and due date.",
            "Pay through your bank app, JazzCash, EasyPaisa, or the company’s published payment channels.",
            "Keep the transaction ID until the bill status updates on the next cycle."
        }));
    }

    [HttpGet("/complaint-helpline")]
    public IActionResult ComplaintHelpline()
    {
        SetMeta(
            "Electricity Complaint Helpline Numbers",
            "Helpline and complaint numbers for every Pakistan electricity distribution company, plus the PITC complaint portal and what to quote when you call.",
            "DISCO helpline, electricity complaint, LESCO helpline");
        SetPageJsonLd("Electricity Complaint Helpline Numbers", (string)ViewData["Description"]!);
        return View("Guide", model: ("Electricity Complaint and Helpline Numbers", new[]
        {
            "Use the company printed on your bill. Helpline numbers are published by each DISCO and may change.",
            "Have your 14-digit reference number ready before you call.",
            "For office locations and coverage, see the offices page linked below."
        }));
    }

    [HttpGet("/about-us")]
    public IActionResult About()
    {
        SetMeta(
            "About Us",
            "WAPDA Bills helps Pakistan consumers open electricity duplicate bills for LESCO, MEPCO, IESCO, FESCO and other DISCOs — free and independent.",
            "about WAPDA Bills, electricity bill checker Pakistan");
        SetPageJsonLd("About Us", (string)ViewData["Description"]!);
        return View("About");
    }

    [HttpGet("/about")]
    public IActionResult AboutRedirect() => RedirectToActionPermanent(nameof(About));

    [HttpGet("/privacy-policy")]
    public IActionResult Privacy()
    {
        SetMeta(
            "Privacy Policy",
            "Privacy policy for WAPDA Bills covering AdSense cookies, logs, analytics, and bill lookup data practices.",
            "privacy policy, AdSense cookies, WAPDA Bills privacy");
        SetPageJsonLd("Privacy Policy", (string)ViewData["Description"]!);
        return View("Privacy");
    }

    [HttpGet("/privacy")]
    public IActionResult PrivacyRedirect() => RedirectToActionPermanent(nameof(Privacy));

    [HttpGet("/terms-and-conditions")]
    public IActionResult Terms()
    {
        SetMeta(
            "Terms & Conditions",
            "Terms and conditions for using the WAPDA Bills electricity bill checker: permitted use, no official affiliation, bill data, and liability limits.",
            "terms and conditions, WAPDA Bills terms");
        SetPageJsonLd("Terms & Conditions", (string)ViewData["Description"]!);
        return View("Terms");
    }

    [HttpGet("/terms")]
    public IActionResult TermsRedirect() => RedirectToActionPermanent(nameof(Terms));

    [HttpGet("/disclaimer")]
    public IActionResult Disclaimer()
    {
        SetMeta(
            "Legal Disclaimer",
            "Disclaimer: WAPDA Bills is a third-party helper with no official link to WAPDA, NEPRA or any government DISCO. Verify amounts on your bill.",
            "legal disclaimer, WAPDA Bills disclaimer, third party");
        SetPageJsonLd("Legal Disclaimer", (string)ViewData["Description"]!);
        return View("Disclaimer");
    }

    [HttpGet("/contact-us")]
    public IActionResult Contact(bool sent = false)
    {
        SetContactMeta();
        ViewData["ContactSent"] = sent;
        SetPageJsonLd("Contact Us", (string)ViewData["Description"]!);
        return View(new ContactFormModel());
    }

    [HttpGet("/contact")]
    public IActionResult ContactRedirect() => RedirectToActionPermanent(nameof(Contact));

    [HttpPost("/contact-us")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Contact(ContactFormModel model, CancellationToken cancellationToken)
    {
        SetContactMeta();

        if (!string.IsNullOrWhiteSpace(model.Website))
        {
            _logger.LogInformation("Contact honeypot triggered; message discarded.");
            return RedirectToAction(nameof(Contact), new { sent = true });
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        _db.ContactMessages.Add(new ContactMessage
        {
            Name = model.Name.Trim(),
            Email = model.Email.Trim(),
            Message = model.Message.Trim(),
            CreatedAt = DateTime.UtcNow,
            UserAgent = Truncate(Request.Headers.UserAgent.ToString(), 300)
        });
        await _db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Contact message stored from {EmailHost}", EmailHost(model.Email));

        return RedirectToAction(nameof(Contact), new { sent = true });
    }

    private void SetContactMeta()
    {
        SetMeta(
            "Contact Us",
            "Contact WAPDA Bills for website feedback, privacy questions or legal notices. Tell us the page and what went wrong and we will look into it.",
            "contact WAPDA Bills, privacy email, electricity bill support");
        ViewData["PublicEmail"] = _config["Contact:PublicEmail"] ?? "privacy@example.com";
        ViewData["PrivacyEmail"] = _config["Contact:PrivacyEmail"] ?? _config["Contact:PublicEmail"] ?? "privacy@example.com";
    }

    private void SetMeta(string title, string description, string keywords)
    {
        ViewData["Title"] = title + " | WAPDA Bills";
        ViewData["Description"] = description;
        ViewData["Keywords"] = keywords;
    }

    /// <summary>WebPage + BreadcrumbList JSON-LD for this page (Home → page).</summary>
    private void SetPageJsonLd(string name, string description)
    {
        var url = SiteUrl.Canonical(Request);
        var origin = SiteUrl.Origin(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, name, description,
            [("Home", origin + "/"), (name, url)]);
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? value : value.Length <= max ? value : value[..max];

    private static string EmailHost(string email)
    {
        var at = email.IndexOf('@');
        return at >= 0 && at < email.Length - 1 ? email[(at + 1)..] : "unknown";
    }
}
