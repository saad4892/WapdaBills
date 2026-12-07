using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

public class BillController : Controller
{
    private static readonly HttpClient SnapsClient = new()
    {
        Timeout = TimeSpan.FromSeconds(30)
    };

    private readonly PitcBillService _bills;

    public BillController(PitcBillService bills)
    {
        _bills = bills;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Open(LookupForm form, CancellationToken cancellationToken)
    {
        var company = DiscoCatalog.Find(form.Company);
        if (company is null)
        {
            form.Error = "Select a region and a company first.";
            SetHomeMeta();
            return View("~/Views/Home/Index.cshtml", form);
        }

        if (!company.Regions.Contains(form.Region))
        {
            form.Region = company.Regions[0];
        }

        if (!company.UsesPitc)
        {
            // K-Electric guidance page: not a bill result, never indexed.
            ViewData["Title"] = "K-Electric Bill | WAPDA Bills";
            ViewData["Description"] = "K-Electric bills are not on the PITC portal. Use the 13-digit account number on the official K-Electric site, KE Live, or SMS 8119.";
            ViewData["Robots"] = "noindex, nofollow";
            ViewData["NoCanonical"] = true;
            return View("Ke", company);
        }

        var searchBy = form.SearchBy == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(form.Number, searchBy, form.Ru, out var number, out var ru, out var error))
        {
            form.Error = error;
            form.SearchBy = searchBy;
            SetHomeMeta();
            return View("~/Views/Home/Index.cshtml", form);
        }

        var result = await _bills.GetAsync(company, number, searchBy, ru, cancellationToken);
        if (!result.Success)
        {
            form.Number = number;
            form.SearchBy = searchBy;
            form.Ru = ru;
            form.Error = result.Error;
            SetHomeMeta();
            return View("~/Views/Home/Index.cshtml", form);
        }

        return RedirectToAction(nameof(Result), new
        {
            company = company.Code,
            number = result.Number,
            by = result.SearchBy,
            ru = result.RuUsed
        });
    }

    /// <summary>
    /// The error re-render shows the homepage view, so it must carry the
    /// homepage title/description — otherwise the SeoFilter fallback title
    /// (the generic site title) is used instead.
    /// </summary>
    private void SetHomeMeta()
    {
        ViewData["Title"] = "Check Electricity Bill Online in Pakistan | WAPDA Bills";
        ViewData["Description"] =
            "Check your duplicate electricity bill online in Pakistan for LESCO, MEPCO, IESCO, K-Electric and all DISCOs. Free, fast, by reference number.";
    }

    [HttpGet]
    public async Task<IActionResult> Result(
        string company,
        string number,
        string by,
        string? ru,
        CancellationToken cancellationToken)
    {
        // Personal bill pages are never indexed and never canonicalized:
        // the URL carries a private reference number, and the H1 used to
        // expose the consumer's name (now the company name instead).
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;

        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            return MissingResult("Select a company and enter a valid reference number.");
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(number, searchBy, ru, out var normalized, out var usedRu, out _))
        {
            return MissingResult("The reference number or customer ID does not look right. Check the digits and try again.");
        }

        var result = await _bills.GetAsync(disco, normalized, searchBy, usedRu, cancellationToken);
        if (!result.Success)
        {
            return MissingResult(result.Error ?? "We could not open that bill. Check the number and try again.");
        }

        ViewData["Title"] = $"{disco.ShortName} Duplicate Bill";
        ViewData["Description"] = $"Duplicate {disco.ShortName} electricity bill for reference {result.Number}. Payable amount, due date and units from the official PITC record.";
        Response.Headers.CacheControl = "no-store";
        return View(result);
    }

    /// <summary>Bill-not-found renders the Missing view with a real 404 status (not a 200 soft-404).</summary>
    private IActionResult MissingResult(string message)
    {
        ViewData["Title"] = "Bill not found | WAPDA Bills";
        ViewData["Description"] = "This bill could not be opened. Check the reference number or company and try again.";
        ViewData["Message"] = message;
        Response.StatusCode = StatusCodes.Status404NotFound;
        return View("Missing");
    }

    [HttpGet]
    public async Task<IActionResult> Document(
        string company,
        string number,
        string by,
        string? ru,
        CancellationToken cancellationToken)
    {
        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            return Content("<p>Bill not found.</p>", "text/html");
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(number, searchBy, ru, out var normalized, out var usedRu, out _))
        {
            return Content("<p>Bill not found.</p>", "text/html");
        }

        var result = await _bills.GetAsync(disco, normalized, searchBy, usedRu, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        // The bill document is private data served in an iframe: never indexed.
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        if (!result.Success)
        {
            return Content($"<p>{System.Net.WebUtility.HtmlEncode(result.Error)}</p>", "text/html");
        }

        return Content(result.DisplayHtml, "text/html; charset=utf-8");
    }

    [HttpPost("/api/snaps")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Snaps(CancellationToken cancellationToken)
    {
        string raw;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
        {
            raw = await reader.ReadToEndAsync(cancellationToken);
        }

        if (raw.Length is 0 or > 400)
        {
            return BadRequest();
        }

        string refNo;
        string billMonth;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            refNo = doc.RootElement.TryGetProperty("REF_NO", out var refNode) ? refNode.GetString() ?? "" : "";
            billMonth = doc.RootElement.TryGetProperty("BILL_MONTH", out var monthNode) ? monthNode.GetString() ?? "" : "";
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        if (refNo.Length is < 10 or > 16 || billMonth.Length is < 6 or > 20)
        {
            return BadRequest();
        }

        var payload = JsonSerializer.Serialize(new { REF_NO = refNo, BILL_MONTH = billMonth });
        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            "https://usersnap.pitc.com.pk/api/SnapsForDuplicateBill/ToDuplicate")
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        message.Headers.Accept.ParseAdd("application/json");

        using var response = await SnapsClient.SendAsync(message, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new ContentResult
        {
            StatusCode = (int)response.StatusCode,
            Content = body,
            ContentType = "application/json"
        };
    }
}
