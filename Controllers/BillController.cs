using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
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
    private readonly BillPdfService _pdf;
    private readonly IMemoryCache _cache;

    /// <summary>Captured bill photos live as long as the bill lookup cache
    /// (15 minutes): long enough to download, never stored on disk.</summary>
    private static readonly TimeSpan BillPhotoFor = TimeSpan.FromMinutes(15);

    /// <summary>Reject anything bigger than a full-page bill photo.</summary>
    private const int MaxBillPhotoBytes = 5 * 1024 * 1024;

    public BillController(PitcBillService bills, BillPdfService pdf, IMemoryCache cache)
    {
        _bills = bills;
        _pdf = pdf;
        _cache = cache;
    }

    private static string BillPhotoKey(string companyCode, string normalized, string searchBy, string usedRu) =>
        $"billphoto:{companyCode}:{normalized}:{searchBy}:{usedRu}";

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("lookup")]
    public async Task<IActionResult> Open(LookupForm form, CancellationToken cancellationToken)
    {
        PrivateBillResponse();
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
            // The form now collects the 13-digit account number inline
            // (label swaps when KE is selected), so validate it here and
            // hand it to the guidance page — the user copies it onto the
            // official KE site instead of retyping it.
            var keNumber = new string((form.Number ?? "").Where(char.IsDigit).ToArray());
            if (keNumber.Length != company.Provider.ReferenceDigits)
            {
                form.Error = $"Enter the {company.Provider.ReferenceDigits}-digit {company.ShortName} account number.";
                SetHomeMeta();
                return View("~/Views/Home/Index.cshtml", form);
            }

            ViewData["Title"] = "K-Electric Bill | Apna Bills";
            ViewData["Description"] = "K-Electric bills are not on the PITC portal. Use the 13-digit account number on the official K-Electric site, KE Live, or SMS 8119.";
            ViewData["Robots"] = "noindex, nofollow";
            ViewData["NoCanonical"] = true;
            ViewData["KeAccountNumber"] = keNumber;
            return View("Ke", company);
        }

        var searchBy = form.SearchBy == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(company, form.Number, searchBy, form.Ru, out var number, out var ru, out var error))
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
    /// <summary>AB-27: every bill response is private data. noindex +
    /// no canonical + no-store + X-Robots-Tag from the first line, so
    /// error re-renders (POST /Bill/Open showing the homepage) can never
    /// be indexed as a /Bill/Open duplicate or cached.</summary>
    private void PrivateBillResponse()
    {
        ViewData["Robots"] = "noindex, nofollow";
        ViewData["NoCanonical"] = true;
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    private void SetHomeMeta()
    {
        ViewData["Title"] = "Check Electricity Bill Online in Pakistan | Apna Bills";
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
        PrivateBillResponse();

        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            return MissingResult("Select a company and enter a valid reference number.");
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(disco, number, searchBy, ru, out var normalized, out var usedRu, out _))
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

    /// <summary>
    /// Stores a photo of the original bill (PNG captured from the result-page
    /// bill iframe) so the next PDF download can include it. The photo is
    /// keyed to the exact bill and lives only in memory for 15 minutes; a
    /// missing or bad photo never breaks the download — the PDF just ships
    /// without the photo pages. Never indexed, never cached by the browser.
    /// </summary>
    [HttpPost("/Bill/BillImage")]
    [EnableRateLimiting("lookup")]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public IActionResult BillImage([FromBody] JsonElement body)
    {
        PrivateBillResponse();
        var company = body.TryGetProperty("company", out var c) ? c.GetString() : null;
        var number = body.TryGetProperty("number", out var n) ? n.GetString() : null;
        var by = body.TryGetProperty("by", out var b) ? b.GetString() : null;
        var ru = body.TryGetProperty("ru", out var r) ? r.GetString() : null;
        var image = body.TryGetProperty("image", out var i) ? i.GetString() : null;

        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            return BadRequest(new { error = "Unknown company." });
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(disco, number, searchBy, ru, out var normalized, out var usedRu, out _))
        {
            return BadRequest(new { error = "Bad reference number." });
        }

        // JPEG (current capture) or PNG (older cached pages).
        var prefix = image is not null && image.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal)
            ? "data:image/jpeg;base64,"
            : image is not null && image.StartsWith("data:image/png;base64,", StringComparison.Ordinal)
                ? "data:image/png;base64,"
                : null;
        if (prefix is null)
        {
            return BadRequest(new { error = "Expected a bill photo." });
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(image![prefix.Length..]);
        }
        catch (FormatException)
        {
            return BadRequest(new { error = "Bad photo data." });
        }

        if (bytes.Length == 0 || bytes.Length > MaxBillPhotoBytes)
        {
            return BadRequest(new { error = "Photo too large." });
        }

        // Image signature check: never store an arbitrary blob as a photo.
        var isPng = bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        var isJpeg = bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;
        if (!isPng && !isJpeg)
        {
            return BadRequest(new { error = "Not a bill photo." });
        }

        _cache.Set(BillPhotoKey(disco.Code, normalized, searchBy, usedRu), bytes, BillPhotoFor);
        return new JsonResult(new { ok = true });
    }

    /// <summary>
    /// Clean duplicate-bill summary PDF (GET /Bill/Download). Same lookup
    /// and validation as Result, but returns the PDF as an attachment so
    /// the browser downloads it directly instead of showing a page. The
    /// PDF lists only the eight real fields the PITC record returns — the
    /// full bill stays on the result page. Never indexed, never cached.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Download(
        string company,
        string number,
        string by,
        string? ru,
        CancellationToken cancellationToken)
    {
        PrivateBillResponse();

        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            return MissingResult("Select a company and enter a valid reference number.");
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(disco, number, searchBy, ru, out var normalized, out var usedRu, out _))
        {
            return MissingResult("The reference number or customer ID does not look right. Check the digits and try again.");
        }

        var result = await _bills.GetAsync(disco, normalized, searchBy, usedRu, cancellationToken);
        if (!result.Success)
        {
            return MissingResult(result.Error ?? "We could not open that bill. Check the number and try again.");
        }

        // The photo key must use the same normalized values the upload used
        // (TryNormalize's outputs), not the fetch result's reformatted ones.
        var photo = _cache.TryGetValue(BillPhotoKey(disco.Code, normalized, searchBy, usedRu), out byte[]? cached) ? cached : null;
        var pdf = _pdf.Build(result.Summary, disco, result.Number, result.RuUsed, result.Detail, photo);
        var fileName = SanitizeFileName($"{disco.ShortName}-{result.Number}-bill.pdf");
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        return File(pdf, "application/pdf", fileName);
    }

    private static string SanitizeFileName(string name)
    {
        var safe = new string(name.Select(c => char.IsLetterOrDigit(c) || c is '-' or '.' or '_' ? c : '-').ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "bill.pdf" : safe;
    }

    /// <summary>Bill-not-found renders the Missing view with a real 404 status (not a 200 soft-404).</summary>
    private IActionResult MissingResult(string message)
    {
        ViewData["Title"] = "Bill not found | Apna Bills";
        ViewData["Description"] = "This bill could not be opened. Check the reference number or company and try again.";
        ViewData["Message"] = message;
        PrivateBillResponse();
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
        // Headers before every return (AB-27): early errors were soft-200
        // with no noindex/no-store. Real 404 for bad input / not found;
        // the result-page iframe renders the same HTML body either way.
        PrivateBillResponse();
        var disco = DiscoCatalog.Find(company);
        if (disco is null || !disco.UsesPitc)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Content("<p>Bill not found.</p>", "text/html");
        }

        var searchBy = by == "appno" ? "appno" : "refno";
        if (!PitcBillService.TryNormalize(disco, number, searchBy, ru, out var normalized, out var usedRu, out _))
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Content("<p>Bill not found.</p>", "text/html");
        }

        var result = await _bills.GetAsync(disco, normalized, searchBy, usedRu, cancellationToken);
        if (!result.Success)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Content($"<p>{System.Net.WebUtility.HtmlEncode(result.Error)}</p>", "text/html");
        }

        return Content(result.DisplayHtml, "text/html; charset=utf-8");
    }

    [HttpPost("/api/snaps")]
    [IgnoreAntiforgeryToken]
    [EnableRateLimiting("lookup")]
    public async Task<IActionResult> Snaps(CancellationToken cancellationToken)
    {
        PrivateBillResponse();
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
