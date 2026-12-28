using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class SeoPagesController : Controller
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly ILogger<SeoPagesController> _logger;
    private readonly ContentSettingsService _content;

    public SeoPagesController(AppDbContext db, IConfiguration config, ILogger<SeoPagesController> logger, ContentSettingsService content)
    {
        _db = db;
        _config = config;
        _logger = logger;
        _content = content;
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
        // from the nav title: e.g. "LESCO Bill Online Check | Apna Bills"
        // while the H1 stays "LESCO Bill Online". Admin → Pages can override
        // them per DISCO (providers/disco.{code}.seo.title and
        // .seo.description); blank means "use the shipped DiscoSeo text".
        var code = link.CompanyCode ?? (link.Href == "/ajked-bill" ? "ajked" : null);
        var seo = DiscoSeo.Find(code);
        var seoTitle = code is null
            ? seo?.SeoTitle ?? link.Title
            : _content.Get("providers", $"disco.{code}.seo.title", seo?.SeoTitle ?? link.Title);
        var seoDescription = code is null
            ? seo?.SeoDescription
                ?? (company is null
                    ? $"{link.Title}. {link.Description}. Check and open your electricity bill online in Pakistan."
                    : $"Check {company.ShortName} ({company.FullName}) electricity bills online. Coverage: {_content.DiscoCoverage(company)}.")
            : _content.Get("providers", $"disco.{code}.seo.description", seo?.SeoDescription
                ?? (company is null
                    ? $"{link.Title}. {link.Description}. Check and open your electricity bill online in Pakistan."
                    : $"Check {company.ShortName} ({company.FullName}) electricity bills online. Coverage: {_content.DiscoCoverage(company)}."));
        ViewData["Title"] = seoTitle + " | Apna Bills";
        ViewData["Description"] = seoDescription;
        ViewData["Keywords"] = $"{link.Title}, {company?.ShortName} bill, electricity bill Pakistan, duplicate bill";
        ViewData["NavLink"] = link;
        ViewData["Company"] = company;
        ViewData["Seo"] = seo;
        ViewData["CheckerUrl"] = SiteNav.CheckerUrl(link.CompanyCode, link.RegionKey ?? company?.Regions.FirstOrDefault());
        SetPageJsonLd(seoTitle, (string)ViewData["Description"]!, true);
        ViewData["HreflangEn"] = SiteUrl.CanonicalOrigin + link.Href;
        ViewData["HreflangUr"] = SiteUrl.CanonicalOrigin + "/ur" + link.Href;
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

        ViewData["Title"] = hub.MetaTitle + " | Apna Bills";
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
        SetPageJsonLd("Electricity Bill Calculator Pakistan", (string)ViewData["Description"]!, true);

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
        SetPageJsonLd("Electricity Peak Hours Timing Pakistan", (string)ViewData["Description"]!, true);
        return View("PeakHours");
    }

    [HttpGet("/unit-rates-tariff")]
    public IActionResult UnitRates()
    {
        SetMeta(
            "Per Unit Electricity Tariff Pakistan",
            "Per-unit electricity tariff slabs in Pakistan, protected vs unprotected rates and the 200-unit rule. Dated and sourced to NEPRA — verify on your bill.",
            "electricity tariff Pakistan, per unit rate, NEPRA slabs");
        SetPageJsonLd("Per Unit Electricity Tariff Pakistan", (string)ViewData["Description"]!, true);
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
        ViewData["HreflangEn"] = SiteUrl.CanonicalOrigin + "/how-to-check-bill";
        ViewData["HreflangUr"] = SiteUrl.CanonicalOrigin + "/ur/how-to-check-bill";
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

    // -- Tools hub + calculators (server-side GET forms, like the bill calculator) --

    /// <summary>Tools hub: all 10 tools (bill checker + 9 calculators) in one place.</summary>
    // AB-13: /calculators was a 404; the hub is /tools.
    [HttpGet("/calculators")]
    public IActionResult CalculatorsRedirect() => RedirectPermanent("/tools");

    [HttpGet("/tools")]
    public IActionResult ToolsHub()
    {
        SetMeta(
            _content.Get("tools.hub", "seo.title", "Electricity Bill Tools Pakistan"),
            _content.Get("tools.hub", "description", "Free electricity bill tools for Pakistan: estimate your bill, check appliances, solar savings, meter readings, surcharge, sanctioned load and more."),
            "electricity bill tools Pakistan, bill calculator, appliance calculator, solar calculator");
        SetPageJsonLd("Electricity Bill Tools Pakistan", (string)ViewData["Description"]!, true);
        return View("ToolsHub");
    }

    /// <summary>
    /// Meter reading calculator: previous + current reading -&gt; units consumed
    /// and an estimated bill from <see cref="TariffRates"/> (S.R.O. 279(I)/2026).
    /// </summary>
    [HttpGet("/meter-reading-calculator")]
    public IActionResult MeterReadingCalculator(int? previous, int? current, string? category, decimal? load)
    {
        SetMeta(
            _content.Get("tools.meter", "seo.title", "Meter Reading Calculator"),
            _content.Get("tools.meter", "description", "Work out units consumed from your meter readings and estimate the bill. Previous reading, current reading, and what an estimated reading means."),
            "meter reading calculator, units consumed, electricity meter reading Pakistan");
        SetPageJsonLd("Meter Reading Calculator", (string)ViewData["Description"]!, true);
        var cat = string.IsNullOrWhiteSpace(category) ? "unprotected" : category.Trim().ToLowerInvariant();
        ViewData["Previous"] = previous;
        ViewData["Current"] = current;
        ViewData["Category"] = cat;
        ViewData["Load"] = load ?? 1m;
        if (previous is not null && current is not null)
        {
            if (current < previous)
            {
                ViewData["EstimateError"] = "The current reading is lower than the previous reading. A meter reading never goes down — check the numbers, or ask your DISCO if the meter was replaced.";
            }
            else if (current == previous)
            {
                ViewData["ZeroUnits"] = true;
            }
            else
            {
                var units = current.Value - previous.Value;
                var (result, error) = TariffRates.Estimate(units, cat, load ?? 1m);
                ViewData["Units"] = units;
                ViewData["Estimate"] = result;
                ViewData["EstimateError"] = error;
            }
        }

        return View("MeterReading");
    }

    /// <summary>
    /// Reference number validator: checks the 14-digit + U/R letter format and
    /// explains exactly what is wrong when it is not. Format only — it does not
    /// confirm the number exists or which DISCO it belongs to.
    /// </summary>
    [HttpGet("/reference-number-validator")]
    public IActionResult ReferenceValidator(string? reference, string? letter)
    {
        SetMeta(
            _content.Get("tools.reference", "seo.title", "Reference Number Validator"),
            _content.Get("tools.reference", "description", "Check your 14-digit electricity reference number and U/R letter format before you search. Finds exactly what is wrong and how to fix it."),
            "how to find electricity reference number, 14-digit reference number, reference number validator");
        SetPageJsonLd("Reference Number Validator", (string)ViewData["Description"]!, true);
        var digits = (reference ?? string.Empty).Trim().Replace(" ", string.Empty).Replace("-", string.Empty);
        var letterValue = (letter ?? string.Empty).Trim().ToUpperInvariant();
        var problems = new List<string>();
        if (!string.IsNullOrWhiteSpace(reference) || !string.IsNullOrWhiteSpace(letter))
        {
            if (string.IsNullOrWhiteSpace(digits))
            {
                problems.Add("Enter the 14-digit reference number from your bill.");
            }
            else
            {
                if (digits.Length != 14)
                {
                    problems.Add($"Your number has {digits.Length} digit{(digits.Length == 1 ? "" : "s")} — a reference number has exactly 14 digits.");
                }

                if (digits.Any(c => !char.IsDigit(c)))
                {
                    problems.Add("Your number contains letters or symbols — use digits only (0–9).");
                }
            }

            if (string.IsNullOrWhiteSpace(letterValue))
            {
                problems.Add("Choose the letter printed with the number: U (urban) or R (rural). The letter is separate — do not type it inside the 14 digits.");
            }
            else if (letterValue is not ("U" or "R"))
            {
                problems.Add($"“{letterValue}” is not a valid letter — it must be U or R.");
            }

            ViewData["Reference"] = digits;
            ViewData["Letter"] = letterValue;
            ViewData["Problems"] = problems;
            ViewData["IsValid"] = problems.Count == 0;
        }

        return View("ReferenceValidator");
    }

    /// <summary>
    /// Bill comparison: two bills (units + amount each) -&gt; difference in units
    /// and amount, percentage change, and the likely reasons to check.
    /// </summary>
    [HttpGet("/bill-comparison")]
    public IActionResult BillComparison(int? units1, decimal? amount1, int? units2, decimal? amount2)
    {
        SetMeta(
            _content.Get("tools.compare", "seo.title", "Compare Electricity Bills"),
            _content.Get("tools.compare", "description", "Compare two electricity bills side by side: units, amount and percentage change, and the likely reasons your bill went up or down."),
            "compare electricity bills Pakistan, why is my electricity bill high, bill comparison");
        SetPageJsonLd("Compare Electricity Bills", (string)ViewData["Description"]!, true);
        ViewData["Units1"] = units1;
        ViewData["Amount1"] = amount1;
        ViewData["Units2"] = units2;
        ViewData["Amount2"] = amount2;
        if (units1 is not null && amount1 is not null && units2 is not null && amount2 is not null)
        {
            if (units1 <= 0 || units2 <= 0)
            {
                ViewData["CompareError"] = "Both bills need units above zero — a bill with 0 units cannot be compared.";
            }
            else if (amount1 < 0 || amount2 < 0)
            {
                ViewData["CompareError"] = "Bill amounts cannot be negative.";
            }
            else
            {
                ViewData["UnitsDiff"] = units2.Value - units1.Value;
                ViewData["AmountDiff"] = amount2.Value - amount1.Value;
                ViewData["UnitsPct"] = (decimal)(units2.Value - units1.Value) / units1.Value * 100m;
                ViewData["AmountPct"] = amount1.Value == 0 ? (decimal?)null : (amount2.Value - amount1.Value) / amount1.Value * 100m;
                ViewData["Rate1"] = amount1.Value / units1.Value;
                ViewData["Rate2"] = amount2.Value / units2.Value;
            }
        }

        return View("BillComparison");
    }

    /// <summary>
    /// DISCO finder: pick a city -&gt; the DISCO (or DISCOs) covering it, with a
    /// link to that DISCO's bill page. City data comes from
    /// <see cref="ContentSettingsService.DiscoCoverage"/> — the admin-editable
    /// coverage list (catalog text is only the fallback). No city mapping is
    /// invented here.
    /// </summary>
    [HttpGet("/find-your-disco")]
    public IActionResult DiscoFinder(string? city)
    {
        SetMeta(
            _content.Get("tools.finder", "seo.title", "Find Your DISCO by City"),
            _content.Get("tools.finder", "description", "Find which electricity distribution company (DISCO) covers your city — LESCO, MEPCO, IESCO, K-Electric and all 13 — then open the right bill page."),
            "which DISCO covers my city, find my electricity company, LESCO MEPCO coverage by city");
        SetPageJsonLd("Find Your DISCO by City", (string)ViewData["Description"]!, true);
        var cities = DiscoCatalog.All
            .SelectMany(c => _content.DiscoCoverage(c).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(place => (City: place, Company: c)))
            .GroupBy(x => x.City, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Company).DistinctBy(c => c.Code).ToList(), StringComparer.OrdinalIgnoreCase);
        ViewData["Cities"] = cities;
        var query = (city ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(query))
        {
            ViewData["City"] = query;
            if (cities.TryGetValue(query, out var matches))
            {
                ViewData["Matches"] = matches;
            }
            else
            {
                // Coverage entries are not always bare city names ("Karachi and
                // adjoining areas"), so a query that is the first word of a
                // single entry resolves to it instead of failing.
                var wordMatches = cities.Keys
                    .Where(name => name.StartsWith(query, StringComparison.OrdinalIgnoreCase)
                        || name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .Any(word => string.Equals(word, query, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
                if (wordMatches.Count == 1)
                {
                    ViewData["City"] = wordMatches[0];
                    ViewData["Matches"] = cities[wordMatches[0]];
                }
                else
                {
                    ViewData["Suggestions"] = cities.Keys
                        .Where(name => name.Contains(query, StringComparison.OrdinalIgnoreCase))
                        .Take(8).ToList();
                }
            }
        }

        return View("DiscoFinder");
    }

    /// <summary>
    /// Appliance electricity calculator: pick appliances, hours/day and
    /// quantity -&gt; monthly units per appliance + total + estimated bill from
    /// <see cref="TariffRates"/>. Wattages come from Admin → Content
    /// ("tools.appliance", watts.&lt;key&gt;) with <see cref="ApplianceCatalog"/>
    /// as fallback, and the user can edit every wattage on the page.
    /// </summary>
    [HttpGet("/appliance-electricity-calculator")]
    public IActionResult ApplianceCalculator(string? category, decimal? load)
    {
        SetMeta(
            _content.Get("tools.appliance", "seo.title", "Appliance Electricity Calculator Pakistan"),
            _content.Get("tools.appliance", "description", "Work out what each appliance costs to run: pick your fans, AC, fridge, TV and more, set the hours, and see monthly units and the estimated bill."),
            "appliance electricity calculator Pakistan, ac bill calculator, electricity bill calculator");
        SetPageJsonLd("Appliance Electricity Calculator Pakistan", (string)ViewData["Description"]!, true);
        var cat = string.IsNullOrWhiteSpace(category) ? "unprotected" : category.Trim().ToLowerInvariant();
        ViewData["Category"] = cat;
        ViewData["Load"] = load ?? 1m;
        var rows = new List<ApplianceRow>();
        var submitted = Request.Query.Count > 0;
        foreach (var item in ApplianceCatalog.Items)
        {
            var watts = _content.GetDecimal("tools.appliance", "watts." + item.Key, item.DefaultWatts);
            var hours = item.DefaultHours;
            var qty = 0;
            if (submitted)
            {
                if (decimal.TryParse(Request.Query["watts_" + item.Key], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var w) && w > 0 && w <= 10000)
                {
                    watts = w;
                }

                if (decimal.TryParse(Request.Query["hours_" + item.Key], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var h) && h >= 0 && h <= 24)
                {
                    hours = h;
                }

                if (int.TryParse(Request.Query["qty_" + item.Key], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var q) && q >= 0 && q <= 50)
                {
                    qty = q;
                }
            }

            rows.Add(new ApplianceRow(item.Key, item.Name, watts, hours, qty, watts * hours * 30m * qty / 1000m));
        }

        ViewData["Rows"] = rows;
        ViewData["Submitted"] = submitted;
        var totalUnits = rows.Sum(r => r.MonthlyUnits);
        ViewData["TotalUnits"] = totalUnits;
        if (submitted && totalUnits > 0)
        {
            var (result, error) = TariffRates.Estimate((int)Math.Round(totalUnits), cat, load ?? 1m);
            ViewData["Estimate"] = result;
            ViewData["EstimateError"] = error;
        }

        return View("ApplianceCalculator");
    }

    /// <summary>
    /// Sanctioned load calculator: the same appliance table as the appliance
    /// calculator (wattages from Admin → Content, "tools.appliance") -&gt;
    /// total connected load in kW -&gt; recommended sanctioned load, rounded up
    /// to the next whole kW (minimum 1 kW).
    /// </summary>
    [HttpGet("/sanctioned-load-calculator")]
    public IActionResult LoadCalculator()
    {
        SetMeta(
            _content.Get("tools.load", "seo.title", "Sanctioned Load Calculator"),
            _content.Get("tools.load", "description", "Add up your appliances to find your total connected load in kW, and see the recommended sanctioned load for your connection."),
            "sanctioned load calculator, connected load calculator, electricity load calculator Pakistan");
        SetPageJsonLd("Sanctioned Load Calculator", (string)ViewData["Description"]!, true);
        var rows = new List<LoadRow>();
        var submitted = Request.Query.Count > 0;
        foreach (var item in ApplianceCatalog.Items)
        {
            var watts = _content.GetDecimal("tools.appliance", "watts." + item.Key, item.DefaultWatts);
            var qty = 0;
            if (submitted)
            {
                if (decimal.TryParse(Request.Query["watts_" + item.Key], System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var w) && w > 0 && w <= 10000)
                {
                    watts = w;
                }

                if (int.TryParse(Request.Query["qty_" + item.Key], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var q) && q >= 0 && q <= 50)
                {
                    qty = q;
                }
            }

            rows.Add(new LoadRow(item.Key, item.Name, watts, qty, watts * qty));
        }

        ViewData["Rows"] = rows;
        ViewData["Submitted"] = submitted;
        var totalWatts = rows.Sum(r => r.TotalWatts);
        ViewData["TotalWatts"] = totalWatts;
        ViewData["TotalKw"] = totalWatts / 1000m;
        ViewData["RecommendedKw"] = totalWatts <= 0 ? 0 : (int)Math.Ceiling(totalWatts / 1000m);
        return View("LoadCalculator");
    }

    /// <summary>
    /// Late payment surcharge calculator. Rule verified against K-Electric's
    /// "Know Your Bill" FAQ (directly read) and NEPRA tariff determinations
    /// (wording as in the 7 Jan 2026 determinations, per checkbillsonline):
    /// no surcharge on or before the due date; 5% if paid in full within 3
    /// days after the due date; 10% from day 4; base = billed amount
    /// excluding government taxes and duties. Two points are NOT settled in
    /// the published wording and the page says so: whether the fuel
    /// adjustment sits in the base, and whether the surcharge is charged
    /// again on later arrears. The S.R.O. 1035 number is as cited by KE's
    /// FAQ via secondary pages (not independently verified from the SRO).
    /// A part-payment does not avoid the surcharge. Rates are
    /// Admin-editable ("tools.surcharge").
    /// </summary>
    [HttpGet("/late-payment-surcharge-calculator")]
    public IActionResult SurchargeCalculator(decimal? amount, int? days)
    {
        SetMeta(
            _content.Get("tools.surcharge", "seo.title", "Late Payment Surcharge Calculator"),
            _content.Get("tools.surcharge", "description", "Work out the late payment surcharge on an electricity bill: 5% within 3 days after the due date, 10% from day 4. Enter the bill amount and the days late."),
            "late payment surcharge electricity bill Pakistan, electricity bill late fee, surcharge calculator");
        SetPageJsonLd("Late Payment Surcharge Calculator", (string)ViewData["Description"]!, true);
        ViewData["Amount"] = amount;
        ViewData["Days"] = days;
        if (amount is not null && days is not null)
        {
            if (amount <= 0)
            {
                ViewData["SurchargeError"] = "Enter the bill amount — it must be more than zero.";
            }
            else if (days < 0)
            {
                ViewData["SurchargeError"] = "Days late cannot be negative. Use 0 if you are paying on the due date.";
            }
            else
            {
                var graceDays = _content.GetInt("tools.surcharge", "grace.days", 3);
                var earlyRate = _content.GetDecimal("tools.surcharge", "rate.early.percent", 5m);
                var lateRate = _content.GetDecimal("tools.surcharge", "rate.late.percent", 10m);
                var rate = days == 0 ? 0m : days <= graceDays ? earlyRate : lateRate;
                var surcharge = amount.Value * rate / 100m;
                ViewData["Rate"] = rate;
                ViewData["Surcharge"] = surcharge;
                ViewData["Total"] = amount.Value + surcharge;
                ViewData["GraceDays"] = graceDays;
            }
        }

        return View("Surcharge");
    }

    /// <summary>
    /// Solar savings calculator: monthly units -&gt; recommended system size,
    /// monthly generation, self-consumed / exported split, bill with and
    /// without solar (from <see cref="TariffRates"/>), monthly saving and
    /// simple payback. Assumptions are Admin-editable ("tools.solar") and
    /// printed on the page: generation per kW per day (Pakistan average
    /// ~4.0 kWh/kW/day — Lahore 3.85, Karachi 4.38, Islamabad 3.82, SolarGuide
    /// NASA POWER climatology, corroborated by PVGIS), export rate (NAEPP,
    /// Rs 8.13/unit Apr–Jun 2026, S.R.O. 1501(I)/2026, revised quarterly —
    /// press reports ~Rs 10–11 later in 2026, not a notified figure), system
    /// cost per kW (Rs 105,000–160,000 installed, default Rs 130,000).
    /// Net billing under NEPRA (Prosumer) Regulations 2026 (S.R.O. 251(I)/2026):
    /// imports at the normal tariff, exports credited at NAEPP; system size
    /// must not exceed sanctioned load.
    /// </summary>
    [HttpGet("/solar-savings-calculator")]
    public IActionResult SolarSavings(int? units, string? category, decimal? load, decimal? selfUse, decimal? size, decimal? cost, decimal? sanctionedLoad)
    {
        SetMeta(
            _content.Get("tools.solar", "seo.title", "Solar Savings Calculator Pakistan"),
            _content.Get("tools.solar", "description", "Size a solar system from your monthly units, see how much it generates, what you save every month under net billing, and how fast it pays for itself."),
            "solar net metering Pakistan, solar savings calculator, net billing calculator Pakistan");
        SetPageJsonLd("Solar Savings Calculator Pakistan", (string)ViewData["Description"]!, true);
        var cat = string.IsNullOrWhiteSpace(category) ? "unprotected" : category.Trim().ToLowerInvariant();
        var genPerKwDay = _content.GetDecimal("tools.solar", "generation.per.kw.day", 4.0m);
        var exportRate = _content.GetDecimal("tools.solar", "export.rate", 8.13m);
        var defaultCostPerKw = _content.GetDecimal("tools.solar", "cost.per.kw", 130000m);
        ViewData["Units"] = units;
        ViewData["Category"] = cat;
        ViewData["Load"] = load ?? 1m;
        ViewData["SelfUse"] = selfUse ?? 60m;
        ViewData["Size"] = size;
        ViewData["Cost"] = cost;
        ViewData["SanctionedLoad"] = sanctionedLoad;
        ViewData["GenPerKwDay"] = genPerKwDay;
        ViewData["ExportRate"] = exportRate;
        ViewData["DefaultCostPerKw"] = defaultCostPerKw;
        ViewData["ExportRateLabel"] = _content.Get("tools.solar", "export.rate.label", "Rs 8.13 per unit (Apr–Jun 2026, NEPRA S.R.O. 1501(I)/2026) — NEPRA revises NAEPP quarterly, so confirm the current rate with your DISCO.");
        if (units is null || units <= 0)
        {
            return View("SolarSavings");
        }

        var monthlyPerKw = genPerKwDay * 365m / 12m;
        var recommended = (decimal)Math.Ceiling(units.Value / monthlyPerKw * 2m) / 2m;
        var systemSize = size is not null && size > 0 ? size.Value : recommended;
        var generation = systemSize * monthlyPerKw;
        var selfUsePct = selfUse is null ? 60m : Math.Clamp(selfUse.Value, 0m, 100m);
        var selfConsumed = Math.Min(generation * selfUsePct / 100m, units.Value);
        var exported = generation - selfConsumed;
        var imports = units.Value - selfConsumed;
        var (billWithout, _) = TariffRates.Estimate(units.Value, cat, load ?? 1m);
        TariffRates.EstimateResult? billWith = null;
        if (imports > 0)
        {
            var (withResult, _) = TariffRates.Estimate((int)Math.Round(imports), cat, load ?? 1m);
            billWith = withResult;
        }

        var exportCredit = exported * exportRate;
        var monthlySaving = billWithout is null ? (decimal?)null
            : billWithout.Total - (billWith?.Total ?? 0m) + exportCredit;
        var costPerKw = cost is not null && cost > 0 ? cost.Value / systemSize : defaultCostPerKw;
        var systemCost = cost is not null && cost > 0 ? cost.Value : systemSize * defaultCostPerKw;
        decimal? paybackYears = monthlySaving is > 0 ? systemCost / (monthlySaving.Value * 12m) : null;
        ViewData["RecommendedSize"] = recommended;
        ViewData["SystemSize"] = systemSize;
        ViewData["Generation"] = generation;
        ViewData["SelfConsumed"] = selfConsumed;
        ViewData["Exported"] = exported;
        ViewData["Imports"] = imports;
        ViewData["BillWithout"] = billWithout;
        ViewData["BillWith"] = billWith;
        ViewData["ExportCredit"] = exportCredit;
        ViewData["MonthlySaving"] = monthlySaving;
        ViewData["SystemCost"] = systemCost;
        ViewData["CostPerKw"] = costPerKw;
        ViewData["PaybackYears"] = paybackYears;
        ViewData["SizeCapped"] = sanctionedLoad is not null && systemSize > sanctionedLoad;
        return View("SolarSavings");
    }

    [HttpGet("/about-us")]
    public IActionResult About()
    {
        SetMeta(
            "About Us",
            "Apna Bills helps Pakistan consumers open electricity duplicate bills for LESCO, MEPCO, IESCO, FESCO and other DISCOs — free and independent.",
            "about Apna Bills, electricity bill checker Pakistan");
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
            "Privacy policy for Apna Bills covering AdSense cookies, logs, analytics, and bill lookup data practices.",
            "privacy policy, AdSense cookies, Apna Bills privacy");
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
            "Terms and conditions for using the Apna Bills electricity bill checker: permitted use, no official affiliation, bill data, and liability limits.",
            "terms and conditions, Apna Bills terms");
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
            "Disclaimer: Apna Bills is a third-party helper with no official link to WAPDA, NEPRA or any government DISCO. Verify amounts on your bill.",
            "legal disclaimer, Apna Bills disclaimer, third party");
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
    [EnableRateLimiting("form")]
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
            "Contact Apna Bills for website feedback, privacy questions or legal notices. Tell us the page and what went wrong and we will look into it.",
            "contact Apna Bills, privacy email, electricity bill support");
        ViewData["PublicEmail"] = _config["Contact:PublicEmail"] ?? "info@apnabills.pk";
        ViewData["PrivacyEmail"] = _config["Contact:PrivacyEmail"] ?? _config["Contact:PublicEmail"] ?? "info@apnabills.pk";
    }

    private void SetMeta(string title, string description, string keywords)
    {
        ViewData["Title"] = title + " | Apna Bills";
        ViewData["Description"] = description;
        ViewData["Keywords"] = keywords;
    }

    /// <summary>WebPage + BreadcrumbList JSON-LD for this page (Home → page).</summary>
    private void SetPageJsonLd(string name, string description, bool includeWebApp = false)
    {
        var url = SiteUrl.Canonical(Request);
        var origin = SiteUrl.Origin(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, name, description,
            [("Home", origin + "/"), (name, url)])
            + (includeWebApp ? JsonLd.WebApplication(origin, name, url, description) : "");
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? value : value.Length <= max ? value : value[..max];

    private static string EmailHost(string email)
    {
        var at = email.IndexOf('@');
        return at >= 0 && at < email.Length - 1 ? email[(at + 1)..] : "unknown";
    }
}
