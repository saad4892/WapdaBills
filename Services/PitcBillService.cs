using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using WapdaBill.Models;

namespace WapdaBill.Services;

public sealed class PitcBillService
{
    private const string Portal = "https://bill.pitc.com.pk";
    private const string CaptchaErrorMessage = "We could not read the security code on the company website. Please press Check again in a moment.";
    private const string CaptchaMissingMessage = "The CAPTCHA solver (Tesseract) is not installed on the server, so the bill cannot be checked.";
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(15);

    private readonly IMemoryCache _cache;
    private readonly ILogger<PitcBillService> _logger;
    private readonly ICaptchaSolver _captchaSolver;
    private readonly int _maxAttempts;

    public PitcBillService(IMemoryCache cache, ILogger<PitcBillService> logger, ICaptchaSolver captchaSolver, IConfiguration configuration)
    {
        _cache = cache;
        _logger = logger;
        _captchaSolver = captchaSolver;
        _maxAttempts = configuration.GetValue("Captcha:MaxAttempts", 3);
        if (_maxAttempts < 1)
        {
            _maxAttempts = 1;
        }
        else if (_maxAttempts > 5)
        {
            _maxAttempts = 5;
        }
    }

    public async Task<BillFetchResult> GetAsync(
        DiscoCompany company,
        string number,
        string searchBy,
        string ru,
        CancellationToken cancellationToken)
    {
        var key = $"{company.Code}|{searchBy}|{number}|{ru}";
        if (_cache.TryGetValue(key, out BillFetchResult? cached) && cached is { Success: true })
        {
            return cached;
        }

        var result = await FetchFreshAsync(company, number, searchBy, ru, cancellationToken);
        if (result.Success)
        {
            _cache.Set(result.CacheKey, result, CacheFor);
            if (!string.Equals(key, result.CacheKey, StringComparison.Ordinal))
            {
                _cache.Set(key, result, CacheFor);
            }
        }

        return result;
    }

    private async Task<BillFetchResult> FetchFreshAsync(
        DiscoCompany company,
        string number,
        string searchBy,
        string ru,
        CancellationToken cancellationToken)
    {
        try
        {
            // Without a CAPTCHA solver every attempt would fail on the CAPTCHA
            // anyway; fail fast with an honest message instead of wasting attempts.
            if (!_captchaSolver.Available)
            {
                _logger.LogWarning("CAPTCHA solver is not available; cannot fetch a bill for {Company}.", company.Code);
                return Fail(company, number, searchBy, ru, CaptchaMissingMessage);
            }

            string? html = null;
            var captchaBlocked = false;
            var usedRu = ru;

            // PITC shows a fresh CAPTCHA on every page load. If OCR misreads it,
            // PITC answers "Invalid CAPTCHA" and no bill comes back, so the whole
            // fetch (GET -> solve -> POST, plus the appno/R fallbacks) is retried
            // from scratch with a new image. A response that is NOT a CAPTCHA
            // error and NOT a bill means the number/company is genuinely wrong,
            // so retrying would be pointless and the loop stops.
            for (var attempt = 1; attempt <= _maxAttempts; attempt++)
            {
                var attemptResult = await AttemptFetchAsync(company, number, searchBy, ru, cancellationToken);
                html = attemptResult.Html;
                captchaBlocked = attemptResult.CaptchaFailed;
                usedRu = attemptResult.RuUsed;

                if (IsBill(html, number))
                {
                    break;
                }

                _logger.LogInformation(
                    "PITC fetch attempt {Attempt}/{Max} for {Company}: bill={IsBill}, captchaFailed={CaptchaFailed}",
                    attempt, _maxAttempts, company.Code, false, captchaBlocked);

                if (!captchaBlocked)
                {
                    break;
                }
            }

            if (html is not null && IsBill(html, number))
            {
                var summary = ParseSummary(html);
                return new BillFetchResult
                {
                    Success = true,
                    DisplayHtml = PrepareForDisplay(html),
                    Summary = summary,
                    Detail = ParseBillDetail(html),
                    RuUsed = usedRu,
                    Number = number,
                    SearchBy = searchBy,
                    Company = company
                };
            }

            return Fail(company, number, searchBy, ru,
                html is null ? ProviderDownMessage(company) : ClassifyError(html, company, searchBy));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(company, number, searchBy, ru, ProviderDownMessage(company));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "PITC request failed for {Company}", company.Code);
            return Fail(company, number, searchBy, ru, ProviderDownMessage(company));
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "PITC form could not be read for {Company}", company.Code);
            return Fail(company, number, searchBy, ru, ProviderDownMessage(company));
        }
    }

    /// <summary>One full fetch pass: the main search plus the existing appno and R fallbacks.</summary>
    private async Task<(string Html, bool CaptchaFailed, string RuUsed)> AttemptFetchAsync(
        DiscoCompany company,
        string number,
        string searchBy,
        string ru,
        CancellationToken cancellationToken)
    {
        var html = await RequestBillAsync(company, number, ru, searchBy, postbackRadio: false, cancellationToken);
        if (IsBill(html, number) || IsCaptchaError(html) || IsTerminalError(html))
        {
            return (html, IsCaptchaError(html), ru);
        }

        if (searchBy == "appno")
        {
            html = await RequestBillAsync(company, number, ru, searchBy, postbackRadio: true, cancellationToken);
            if (IsBill(html, number) || IsCaptchaError(html) || IsTerminalError(html))
            {
                return (html, IsCaptchaError(html), ru);
            }
        }

        if (searchBy == "refno" && ru.Length == 0)
        {
            html = await RequestBillAsync(company, number, "R", searchBy, postbackRadio: false, cancellationToken);
            return (html, IsCaptchaError(html), "R");
        }

        return (html, IsCaptchaError(html), ru);
    }

    // PITC's form always carries a hidden "CAPTCHA is required" validator,
    // so that text must NOT count as a captcha failure — only the visible
    // "Invalid CAPTCHA code" response does (verified live 2026-12-21).
    internal static bool IsCaptchaError(string html) =>
        html.Contains("Invalid CAPTCHA", StringComparison.OrdinalIgnoreCase);

    private async Task<string> RequestBillAsync(
        DiscoCompany company,
        string number,
        string ru,
        string searchBy,
        bool postbackRadio,
        CancellationToken cancellationToken)
    {
        var pageUrl = $"{Portal}/{company.PitcSlug}";
        using var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(40) };
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");

        using var get = await client.GetAsync(pageUrl, cancellationToken);
        var html = await get.Content.ReadAsStringAsync(cancellationToken);
        if (!get.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"PITC did not return the {company.ShortName} page ({(int)get.StatusCode}).");
        }

        // PITC shows a CAPTCHA on the form. The image is bound to this session,
        // so it must be downloaded with the same client (same cookies) and the
        // solved code sent back with the search. A fresh page load shows a new
        // image, so each request solves its own.
        var (captchaCode, captchaImageUrl) = await SolveCaptchaAsync(client, pageUrl, html, cancellationToken);

        if (postbackRadio)
        {
            var radioFields = BuildFields(html, number, ru, "appno", includeButton: false);
            radioFields["__EVENTTARGET"] = "rbSearchByList$1";
            if (captchaCode is not null)
            {
                radioFields["captchaInput"] = captchaCode;
            }

            html = await PostFormAsync(client, pageUrl, radioFields, cancellationToken);

            // The postback re-renders the form, usually with a new CAPTCHA image.
            // Re-solve only when the image actually changed; otherwise reuse the code.
            var (freshCode, freshImageUrl) = await SolveCaptchaAsync(client, pageUrl, html, cancellationToken);
            if (freshImageUrl is not null && !string.Equals(freshImageUrl, captchaImageUrl, StringComparison.Ordinal))
            {
                captchaCode = freshCode;
            }
        }

        var fields = BuildFields(html, number, ru, searchBy, includeButton: true);
        if (captchaCode is not null)
        {
            fields["captchaInput"] = captchaCode;
        }

        return await PostFormAsync(client, pageUrl, fields, cancellationToken);
    }

    /// <summary>
    /// Downloads the CAPTCHA image shown on the given page HTML (same session)
    /// and reads it with the configured solver. Returns (null, null) when the
    /// page has no CAPTCHA, (null, imageUrl) when it could not be read.
    /// </summary>
    private async Task<(string? Code, string? ImageUrl)> SolveCaptchaAsync(
        HttpClient client,
        string pageUrl,
        string html,
        CancellationToken cancellationToken)
    {
        var match = Regex.Match(html, "id=\"captchaImage\"[^>]*src=\"([^\"]+)\"", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return (null, null);
        }

        var imageUrl = match.Groups[1].Value;
        if (!imageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            imageUrl = Portal + (imageUrl.StartsWith('/') ? imageUrl : "/" + imageUrl);
        }

        byte[] imageBytes;
        try
        {
            imageBytes = await client.GetByteArrayAsync(imageUrl, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not download the PITC CAPTCHA image.");
            return (null, imageUrl);
        }

        if (imageBytes.Length == 0)
        {
            return (null, imageUrl);
        }

        var code = await _captchaSolver.SolveAsync(imageBytes, cancellationToken);
        if (code is null)
        {
            _logger.LogWarning("CAPTCHA image could not be read; the search will be sent without a code.");
        }

        return (code, imageUrl);
    }

    private static async Task<string> PostFormAsync(
        HttpClient client,
        string pageUrl,
        Dictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(pageUrl, content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"PITC returned {(int)response.StatusCode}.");
        }

        return body;
    }

    private static Dictionary<string, string> BuildFields(
        string html,
        string number,
        string ru,
        string searchBy,
        bool includeButton)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(html, "<input\\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = match.Value;
            var type = Attr(tag, "type");
            if (type.Equals("submit", StringComparison.OrdinalIgnoreCase)
                || type.Equals("radio", StringComparison.OrdinalIgnoreCase)
                || type.Equals("checkbox", StringComparison.OrdinalIgnoreCase)
                || type.Equals("button", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = Attr(tag, "name");
            if (name.Length == 0)
            {
                continue;
            }

            fields[name] = Attr(tag, "value");
        }

        if (!fields.TryGetValue("__VIEWSTATE", out var viewState) || viewState.Length < 20)
        {
            throw new InvalidOperationException("The company bill form could not be read. Try again in a moment.");
        }

        fields["__EVENTTARGET"] = "";
        fields["__EVENTARGUMENT"] = "";
        fields["__LASTFOCUS"] = "";
        fields["rbSearchByList"] = searchBy;
        fields["searchTextBox"] = number;
        fields["ruCodeTextBox"] = searchBy == "refno" ? ru : "";
        if (includeButton)
        {
            fields["btnSearch"] = "Search";
        }

        return fields;
    }

    private static bool IsBill(string html, string number)
    {
        if (!html.Contains("payable-card-amount", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (html.Contains(number, StringComparison.Ordinal))
        {
            return true;
        }

        // Some providers (AJKED 18-digit) print the reference grouped with
        // spaces/dashes on the bill, so the bare digits never appear as one
        // string. Compare digit streams instead of failing a real bill.
        var htmlDigits = new string(html.Where(char.IsDigit).ToArray());
        return htmlDigits.Contains(number, StringComparison.Ordinal);
    }

    private static BillSummary ParseSummary(string html)
    {
        return new BillSummary
        {
            Name = TextAfter(html, @"class=""val-space val-space--address"">\s*<span>(.*?)</span>"),
            Reference = TextAfter(html, @"class=""val-space val-space--ref-no"">\s*([^<]+)"),
            ConsumerId = TextAfter(html, @"CONSUMER ID</span>.*?<div class=""val-space"">\s*([^<]+)"),
            BillMonth = TextAfter(html, @"data-bill-month=""([^""]*)"""),
            DueDate = TextAfter(html, @"class=""right-main-val right-main-val--due"">\s*([^<]+)"),
            PayableWithin = TextAfter(html, @"class=""payable-card-amount"">\s*([^<]+)"),
            PayableAfter = TextAfter(html, @"class=""lp-surcharge-bottom-val"">\s*([^<]+)"),
            Units = TextAfter(html, @"en-lbl"">UNITS</span>.*?<div class=""val-space"">\s*([^<]+)")
        };
    }

    /// <summary>
    /// Parses the full bill from the official PITC bill document: consumer and
    /// meter detail, the charges breakdown, dates, late-payment tiers and the
    /// bill history. The document repeats the bill once more as a payment stub
    /// after "BANK STAMP", so parsing stops there and every lookup takes the
    /// first occurrence. A field the document does not carry stays null.
    /// </summary>
    private static BillDetail ParseBillDetail(string html)
    {
        var stamp = html.IndexOf("BANK STAMP", StringComparison.OrdinalIgnoreCase);
        var doc = stamp >= 0 ? html[..stamp] : html;

        string? Cell(string label) =>
            NullIfEmpty(TextAfter(doc, $@"en-lbl"">{Regex.Escape(label)}</span>.*?<div class=""val-space[^""]*"">(.*?)</div>"));

        string? Charge(string label) =>
            NullIfEmpty(TextAfter(doc, $@"charges-bd-en[^""]*"">{Regex.Escape(label)}</span>.*?<span class=""charges-bd-val[^""]*"">\s*([^<]+)"));

        string? PanelDate(string label) =>
            NullIfEmpty(TextAfter(doc, $@"right-panel-en[^>]*>{Regex.Escape(label)}</span>.*?<span class=""right-panel-date-val"">\s*([^<]+)"));

        string? PaidValue(string label) =>
            NullIfEmpty(TextAfter(doc, $@"payable-card-paid-label"">{Regex.Escape(label)}</span>.*?<span class=""payable-card-paid-val"">\s*([^<]+)"));

        var surcharges = Regex.Matches(doc, @"lp-surcharge-top-val"">\s*([^<]+)", RegexOptions.IgnoreCase | RegexOptions.Singleline)
            .Select(m => Clean(m.Groups[1].Value)).Where(v => v.Length > 0).ToArray();
        var payableAfter = Regex.Matches(doc, @"lp-surcharge-bottom-val"">\s*([^<]+)", RegexOptions.IgnoreCase | RegexOptions.Singleline)
            .Select(m => Clean(m.Groups[1].Value)).Where(v => v.Length > 0).ToArray();

        var history = new List<BillHistoryRow>();
        foreach (Match row in Regex.Matches(doc,
                     @"<div class=""history-row""><div class=""history-cell"">([^<]*)</div><div class=""history-cell"">(?:<span[^>]*>([^<]*)</span>)?</div><div class=""history-cell"">([^<]*)</div><div class=""history-cell"">([^<]*)</div><div class=""history-cell"">([^<]*)</div></div>",
                     RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var month = Clean(row.Groups[1].Value);
            if (month.Length == 0)
            {
                continue;
            }

            history.Add(new BillHistoryRow
            {
                Month = month,
                Status = Clean(row.Groups[2].Value),
                Units = Clean(row.Groups[3].Value),
                Bill = Clean(row.Groups[4].Value),
                Payment = Clean(row.Groups[5].Value)
            });
        }

        return new BillDetail
        {
            Feeder = Cell("FEEDER"),
            SubDivision = Cell("SUB DIVISION"),
            Category = Cell("CATEGORY"),
            TariffCategory = Cell("TARIFF CATEGORY"),
            SanLoad = Cell("SAN LOAD"),
            Tariff = Cell("TARIFF"),
            ConnectionDate = NullIfEmpty(TextAfter(doc, @"CONNECTION DATE</span>.*?<span class=""consumer-extra-text"">\s*([^<]+)")),
            MeterNo = Cell("METER NO"),
            MF = Cell("MF"),
            PreviousReading = Cell("PREVIOUS READING"),
            PresentReading = Cell("PRESENT READING"),
            TotalElectricityCharges = Charge("Total Electricity Charges"),
            Subsidies = Charge("Subsidies"),
            NetElectricityCharges = Charge("Net Electricity Charges"),
            Taxes = Charge("Taxes"),
            CurrentBill = Charge("Current Bill"),
            Arrears = Charge("Arrears"),
            Installment = Charge("Installment"),
            Adjustments = Charge("Adjustments"),
            WECredit = Charge("W.E Credit"),
            LockOpenCredit = Charge("Lock Open Credit"),
            TotalFPA = Charge("Total FPA"),
            GrandTotal = Charge("Grand Total"),
            ReadingDate = PanelDate("READING DATE"),
            IssueDate = PanelDate("ISSUE DATE"),
            SurchargeTill30 = surcharges.Length > 0 ? surcharges[0] : null,
            SurchargeAfter30 = surcharges.Length > 1 ? surcharges[1] : null,
            PayableAfterTill30 = payableAfter.Length > 0 ? payableAfter[0] : null,
            PayableAfter30Plus = payableAfter.Length > 1 ? payableAfter[1] : null,
            AmountPaid = PaidValue("Amount Paid"),
            PaymentDate = PaidValue("Payment Date"),
            History = history
        };
    }

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string TextAfter(string html, string pattern)
    {
        var match = Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        return match.Success ? Clean(match.Groups[1].Value) : "";
    }

    private static string PrepareForDisplay(string html)
    {
        html = Regex.Replace(
            html,
            @"(?<attr>\b(?:href|src|action)\s*=\s*)(?<q>[""'])/(?!/)",
            "${attr}${q}" + Portal + "/",
            RegexOptions.IgnoreCase);
        html = Regex.Replace(
            html,
            @"url\(\s*(?<q>['""]?)/(?!/)",
            "url(${q}" + Portal + "/",
            RegexOptions.IgnoreCase);

        /* PITC's bill page ships with no viewport meta tag: opened
           top-level on a phone it lays out at the 980px fallback width
           and the bill is cut off on the right. The meta below makes the
           bill use the real device width. The style net caps the app
           shell at the iframe width even if PITC's own scaler (which
           floors at 0.5 and centres) runs after our fit. */
        const string hook = """
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <style>html,body{overflow-x:hidden!important;margin:0!important;padding:0!important}.gbn-app-shell{max-width:100%!important;margin-left:0!important;margin-right:auto!important}.bill-canvas-viewport{background:transparent!important;padding:4px 0!important;transition:none!important;margin-left:0!important;margin-right:0!important;left:0!important;right:auto!important;flex:0 0 auto!important;box-sizing:border-box!important}</style>
            <script>
            (function () {
              /* html2canvas (for the PDF bill photo) loads from this site, so
                 the capture runs in the bill's own document. Loaded
                 dynamically so a <base> tag in the PITC page cannot send the
                 relative URL to the PITC host. */
              var hc = document.createElement("script");
              hc.src = location.origin + "/js/html2canvas.min.js";
              document.head.appendChild(hc);
              var api = "usersnap.pitc.com.pk/api/SnapsForDuplicateBill/ToDuplicate";
              if (window.fetch) {
                var original = window.fetch.bind(window);
                window.fetch = function (input, init) {
                  var url = typeof input === "string" ? input : (input && input.url) || "";
                  if (String(url).indexOf(api) !== -1) return original("/api/snaps", init);
                  return original(input, init);
                };
              }
              var origOpen = XMLHttpRequest.prototype.open;
              XMLHttpRequest.prototype.open = function (method, url) {
                if (String(url).indexOf(api) !== -1) arguments[1] = "/api/snaps";
                return origOpen.apply(this, arguments);
              };
              /* The visible height is the bottom of the app shell. scrollHeight
                 is NOT used: the bill tab's border-box keeps its unscaled
                 3143px height (the negative margin-bottom collapses THROUGH
                 the tab, so the tab box stays tall in the scrollable
                 overflow), and scrollHeight over-reports by ~3000px, giving
                 the iframe a huge empty tail below the bill. The shell's own
                 height already accounts for the fit, so its bottom is the
                 true end of the visible content. */
              function visibleHeight() {
                var shell = document.querySelector(".gbn-app-shell");
                if (shell) { return Math.ceil(shell.getBoundingClientRect().bottom + (window.scrollY || 0)); }
                if (document.body) { return document.body.offsetHeight || document.body.scrollHeight || 0; }
                return 0;
              }
              function reportHeight() {
                var height = visibleHeight();
                if (!height) { height = Math.max(document.body.scrollHeight, document.documentElement.scrollHeight); }
                parent.postMessage({ source: "wapda-bill", height: height }, "*");
              }
              /* Fit the PITC A4 bill to the iframe width. PITC's own scaler
                 floors the scale at 0.5 and centres on the page middle, so
                 in a narrow (mobile) iframe the bill lands off-centre to the
                 right with empty space on the left, and its fixed 1123px
                 height leaves a huge empty gap below it. Recompute the fit
                 from the real viewport width: scale = clientWidth / 794
                 (no floor), origin top-left so the bill starts at x=0 and
                 fills the width, and collapse the layout height with the
                 ACTUAL element height so the content below sits directly
                 under the visible bill. PITC's scaler rewrites these styles
                 on DOMContentLoaded + resize, so re-apply whenever it does
                 (MutationObserver, guarded against loops). */
              var BILL_W = 794;
              var fitting = false;
              var watching = false;
              function fitBill() {
                if (fitting || window.__capturing || window.matchMedia("print").matches) { return; }
                fitting = true;
                try {
                  var w = document.documentElement.clientWidth || window.innerWidth;
                  var scale = w / BILL_W;
                  var shell = document.querySelector(".gbn-app-shell");
                  if (shell) { shell.style.maxWidth = w + "px"; shell.style.marginLeft = "0"; shell.style.marginRight = "auto"; }
                  document.querySelectorAll(".bill-canvas-viewport").forEach(function (vp) {
                    var lh = vp.offsetHeight;
                    if (!lh) { return; }
                    var wantMargin = lh * (scale - 1);
                    var curScale = null;
                    var m = /scale\(\s*([0-9.]+)\s*\)/.exec(vp.style.transform || "");
                    if (m) { curScale = parseFloat(m[1]); }
                    var curMargin = parseFloat(vp.style.marginBottom) || 0;
                    if (curScale === null || Math.abs(curScale - scale) > 0.001 ||
                        vp.style.transformOrigin !== "top left" ||
                        vp.style.marginLeft !== "0px" ||
                        Math.abs(curMargin - wantMargin) > 1) {
                      /* PITC centres the 794px sheet in the wider shell
                         (auto margins / flex centring). Scaling from that
                         centred offset pushes the bill right: empty space
                         on the left, right edge cut off, horizontal
                         scroll. Pin the sheet to the left edge first,
                         then scale by exactly iframeWidth/794 so the
                         whole bill fills the width with nothing cut. */
                      var node = vp;
                      while (node && node !== shell && node.parentElement) {
                        node = node.parentElement;
                        node.style.justifyContent = "flex-start";
                        node.style.alignItems = "flex-start";
                        node.style.marginLeft = "0";
                        node.style.marginRight = "auto";
                        node.style.paddingLeft = "0";
                        node.style.paddingRight = "0";
                        if (node === shell) { break; }
                      }
                      vp.style.marginLeft = "0";
                      vp.style.marginRight = "0";
                      vp.style.left = "0";
                      vp.style.right = "auto";
                      vp.style.flex = "0 0 auto";
                      vp.style.boxSizing = "border-box";
                      vp.style.width = BILL_W + "px";
                      vp.style.transform = "scale(" + scale + ")";
                      vp.style.transformOrigin = "top left";
                      vp.style.marginBottom = wantMargin + "px";
                    }
                  });
                } finally { fitting = false; }
                reportHeight();
              }
              function watchBill() {
                if (watching || !window.MutationObserver) { return; }
                var targets = [];
                var shell = document.querySelector(".gbn-app-shell");
                if (shell) { targets.push(shell); }
                document.querySelectorAll(".bill-canvas-viewport").forEach(function (vp) { targets.push(vp); });
                if (!targets.length) { return; }
                watching = true;
                var obs = new MutationObserver(function () { fitBill(); });
                targets.forEach(function (t) { obs.observe(t, { attributes: true, attributeFilter: ["style"] }); });
                /* If PITC re-renders the bill (tab switch, late load), new
                   viewports can appear under the shell: re-fit then too. */
                if (shell) { obs.observe(shell, { childList: true, subtree: true }); }
              }
              /* Photo capture for the PDF (Saad 2026-12-10, fixed 2026-12-11):
                 the result page asks this bill iframe for a photo of the
                 original bill; the iframe renders its bill viewport to a PNG
                 with html2canvas and posts it back. The viewport is unscaled
                 for the capture (its fit transform would shrink the photo)
                 and restored right after; the fit is paused while capturing
                 so the MutationObserver does not re-apply the transform
                 mid-capture.
                 Why the photo was silently missing: the bill carries images
                 from the PITC host (cross-origin from this iframe). Without
                 CORS, drawing one taints the canvas and toDataURL throws a
                 SecurityError, so the capture failed and the PDF shipped
                 without the photo. useCORS below fixes that: images that
                 allow CORS load cleanly and images that do not are skipped —
                 either way the canvas stays usable and the photo is made.
                 html2canvas also loads asynchronously, so a fast Download
                 click used to fail at once; it now waits for the script. */
              function captureBillPhoto() {
                var vp = document.querySelector(".bill-canvas-viewport");
                if (!vp) { parent.postMessage({ source: "wapda-bill-capture", error: "no bill" }, "*"); return; }
                /* Wait for the capture script (up to ~5s) instead of
                   failing at once when Download is clicked early. */
                var waited = 0;
                var waitForLib = function () {
                  if (typeof html2canvas === "function") { runCapture(); return; }
                  waited += 100;
                  if (waited >= 5000) { parent.postMessage({ source: "wapda-bill-capture", error: "no capture" }, "*"); return; }
                  setTimeout(waitForLib, 100);
                };
                var runCapture = function () {
                  window.__capturing = true;
                  var saved = { transform: vp.style.transform, transformOrigin: vp.style.transformOrigin, marginBottom: vp.style.marginBottom, width: vp.style.width };
                  vp.style.transform = "none";
                  vp.style.transformOrigin = "top left";
                  vp.style.marginBottom = "0";
                  vp.style.width = BILL_W + "px";
                  var restored = false;
                  var restore = function () {
                    if (restored) { return; }
                    restored = true;
                    vp.style.transform = saved.transform;
                    vp.style.transformOrigin = saved.transformOrigin;
                    vp.style.marginBottom = saved.marginBottom;
                    vp.style.width = saved.width;
                    window.__capturing = false;
                  };
                  var finish = function (image, error) {
                    restore();
                    parent.postMessage({ source: "wapda-bill-capture", image: image || null, error: image ? null : (error || "capture failed") }, "*");
                    fitBill();
                  };
                  var attempts = 0;
                  var run = function () {
                    attempts++;
                    html2canvas(vp, { backgroundColor: "#ffffff", scale: 1, useCORS: true }).then(function (canvas) {
                      var data;
                      /* JPEG, not PNG: a full-height bill PNG can exceed
                         the upload size limit and be rejected, shipping
                         the PDF without the bill picture. */
                      try { data = canvas.toDataURL("image/jpeg", 0.9); }
                      catch (e) { finish(null, "toDataURL failed: " + (e && e.name ? e.name : e)); return; }
                      finish(data);
                    }).catch(function (err) {
                      if (attempts < 2) { run(); return; }
                      finish(null, "html2canvas failed: " + (err && err.message ? err.message : err));
                    });
                  };
                  run();
                };
                waitForLib();
              }
              window.addEventListener("message", function (event) {
                if (!event.data || event.data.source !== "wapda-bill-capture" || event.data.image || event.source !== window.parent) { return; }
                captureBillPhoto();
              });
              window.addEventListener("load", function () {
                fitBill();
                watchBill();
                reportHeight();
                setTimeout(function () { fitBill(); reportHeight(); }, 700);
                setTimeout(function () { fitBill(); reportHeight(); }, 2000);
                setTimeout(function () { fitBill(); reportHeight(); }, 4000);
                /* PITC can render the bill canvas after the fit timers have
                   run (slow data fetch): keep re-fitting and (re)attaching
                   the watcher for the first 10 seconds so a late bill still
                   lands fitted in the viewport (Saad 2026-12-10). */
                var lateTimer = setInterval(function () { fitBill(); watchBill(); }, 1000);
                setTimeout(function () { clearInterval(lateTimer); }, 10000);
              });
              window.addEventListener("resize", function () { fitBill(); });
              window.addEventListener("orientationchange", function () { setTimeout(fitBill, 120); });
              document.querySelectorAll(".tab").forEach(function (t) {
                t.addEventListener("click", function () {
                  setTimeout(fitBill, 60);
                  setTimeout(fitBill, 350);
                });
              });
            })();
            </script>
            """;

        var head = Regex.Match(html, "<head[^>]*>", RegexOptions.IgnoreCase);
        return head.Success
            ? html.Insert(head.Index + head.Length, hook)
            : hook + html;
    }

    private static string Attr(string tag, string name)
    {
        if (tag.Length == 0)
        {
            return "";
        }

        var match = Regex.Match(tag, $@"\b{name}\s*=\s*(""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return "";
        }

        var raw = match.Groups[2].Success && match.Groups[2].Length > 0
            ? match.Groups[2].Value
            : match.Groups[3].Value;
        return WebUtility.HtmlDecode(raw);
    }

    private static string Clean(string value)
    {
        var text = Regex.Replace(value, "<.*?>", " ");
        text = WebUtility.HtmlDecode(text);
        return Regex.Replace(text, @"\s+", " ").Trim();
    }


    internal static string ProviderDownMessage(DiscoCompany company) =>
        $"The {company.ShortName} bill service is not responding right now. Please try again after a few minutes.";

    internal static bool IsWrongProviderError(string html) =>
        Regex.IsMatch(html, @"does not belongs? to|doesn't belongs? to|not belongs? to|belongs to another|wrong (company|disco|provider)", RegexOptions.IgnoreCase);

    internal static bool IsInvalidNumberError(string html) =>
        Regex.IsMatch(html, @"(ref|reference|app|customer|account)[^<]{0,40}(is )?invalid|invalid (ref|reference|app|customer|account)", RegexOptions.IgnoreCase);

    private static bool IsTerminalError(string html) => IsWrongProviderError(html) || IsInvalidNumberError(html);

    /// <summary>Maps the company portal response to one clear user message.</summary>
    internal static string ClassifyError(string html, DiscoCompany company, string searchBy)
    {
        var kind = searchBy == "appno" ? "customer ID" : "reference number";
        if (IsWrongProviderError(html))
        {
            return $"This {kind} does not belong to {company.ShortName}. Please select the correct electricity company printed on your bill and try again.";
        }

        if (IsCaptchaError(html))
        {
            return CaptchaErrorMessage;
        }

        if (IsInvalidNumberError(html))
        {
            return searchBy == "appno"
                ? "This customer ID is invalid. Please check the digits printed on your bill and try again."
                : $"This reference number is invalid. Please check all {company.Provider.ReferenceDigits} digits printed at the top of your bill and try again.";
        }

        if (Regex.IsMatch(html, @"service unavailable|server error|under maintenance|temporarily unavailable|please try (again )?later", RegexOptions.IgnoreCase))
        {
            return ProviderDownMessage(company);
        }

        return NotFoundMessage(company, searchBy);
    }

    private static string NotFoundMessage(DiscoCompany company, string searchBy)
    {
        var kind = searchBy == "appno" ? "customer ID" : "reference number";
        return $"No bill was found for this {kind} under {company.ShortName}. Please check the number and U/R code, or select the correct electricity company.";
    }

    private static BillFetchResult Fail(
        DiscoCompany company,
        string number,
        string searchBy,
        string ru,
        string error) =>
        new()
        {
            Success = false,
            Error = error,
            Company = company,
            Number = number,
            SearchBy = searchBy,
            RuUsed = ru
        };

    /// <summary>Mainland-format convenience overload (14-digit reference).
    /// Prefer the company overload so each provider's own format applies.</summary>
    public static bool TryNormalize(
        string? input,
        string searchBy,
        string? ru,
        out string number,
        out string usedRu,
        out string? error) =>
        TryNormalize(null, input, searchBy, ru, out number, out usedRu, out error);

    /// <summary>Validates a bill number against the provider's own config:
    /// AJKED takes an 18-digit reference, mainland DISCOs 14 digits, and a
    /// future provider only needs its BillProviderConfig entry.</summary>
    public static bool TryNormalize(
        DiscoCompany? company,
        string? input,
        string searchBy,
        string? ru,
        out string number,
        out string usedRu,
        out string? error)
    {
        var config = company?.Provider
            ?? new BillProviderConfig(BillProviderKind.Pitc, null, 14, "Enter 14-Digit Reference Number");
        var compact = new string((input ?? "").Where(ch => !char.IsWhiteSpace(ch)).ToArray()).ToUpperInvariant();
        var digits = new string(compact.Where(char.IsDigit).ToArray());
        var letter = compact.Length > 0 && (compact[^1] == 'U' || compact[^1] == 'R')
            ? compact[^1].ToString()
            : "";
        usedRu = config.UsesRu
            && (string.Equals(ru, "R", StringComparison.OrdinalIgnoreCase) || letter == "R") ? "R" : "";
        number = digits;

        if (searchBy == "appno" && config.SupportsCustomerId)
        {
            usedRu = "";
            if (digits.Length < config.CustomerIdMinDigits || digits.Length > config.CustomerIdMaxDigits)
            {
                error = digits.Length == 0
                    ? "Please enter your customer ID."
                    : $"This customer ID has {digits.Length} digits. A customer ID must be {config.CustomerIdMinDigits} to {config.CustomerIdMaxDigits} digits — please check it and try again.";
                return false;
            }

            error = null;
            return true;
        }

        if (digits.Length != config.ReferenceDigits)
        {
            error = digits.Length == 0
                ? $"Please enter your {config.ReferenceDigits}-digit reference number."
                : $"This reference number has {digits.Length} digits. It must be exactly {config.ReferenceDigits} digits, printed at the top of your bill — please check it and try again.";
            return false;
        }

        error = null;
        return true;
    }
}
