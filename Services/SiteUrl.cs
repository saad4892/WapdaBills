namespace WapdaBill.Services;

/// <summary>
/// Builds public URLs for canonical tags, Open Graph, sitemap and robots.
/// The live site is served over HTTPS behind an nginx reverse proxy, but the
/// app itself only ever sees plain HTTP on 127.0.0.1 — so the request scheme
/// cannot be trusted for public URLs. Rule: any non-local host is HTTPS.
/// Local/dev hosts (localhost, 127.0.0.1, [::1]) keep the request scheme so
/// local testing still works. Query strings are never included in canonicals.
/// </summary>
public static class SiteUrl
{
    /// <summary>The one public origin (AB-01/AB-02 audit fix, 2026-12-21).
    /// Canonical, OG, JSON-LD, sitemap and robots URLs always use this,
    /// never the request host, so an alias host can never declare itself
    /// canonical. Local dev hosts keep the request origin.</summary>
    public const string CanonicalOrigin = "https://apnabills.pk";
    public const string CanonicalHost = "apnabills.pk";

    public static bool IsLocalHost(string host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
        || string.Equals(host, "[::1]", StringComparison.Ordinal)
        || string.Equals(host, "::1", StringComparison.Ordinal);

    public static string Origin(HttpRequest request)
    {
        return IsLocalHost(request.Host.Host)
            ? $"{request.Scheme}://{request.Host}"
            : CanonicalOrigin;
    }

    public static string Canonical(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        if (path.Length > 1)
        {
            path = path.TrimEnd('/');
        }

        // Extensionless paths canonicalize lowercase (static files keep case).
        var lastSegment = path[(path.LastIndexOf('/') + 1)..];
        if (!lastSegment.Contains('.'))
        {
            path = path.ToLowerInvariant();
        }

        return Origin(request) + path;
    }
}

/// <summary>
/// 301-redirects non-canonical URL variants to the canonical form:
/// trailing slashes ("/lesco-bill/" → "/lesco-bill"), upper-case paths
/// ("/LESCO-BILL" → "/lesco-bill") and the conventional homepage aliases
/// ("/Home", "/Home/Index" → "/"). GET and HEAD only; query strings are
/// preserved. Static files (paths with an extension) and /api/ are skipped.
/// </summary>
public sealed class CanonicalRedirectMiddleware
{
    private readonly RequestDelegate _next;

    public CanonicalRedirectMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        // Never redirect a status-code re-execution: UseStatusCodePagesWithReExecute
        // re-runs the pipeline with path /Home/NotFound, and redirecting that
        // would turn every 404 into a 301 to /home/notfound.
        if (context.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodeReExecuteFeature>() is not null)
        {
            await _next(context);
            return;
        }

        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            var path = request.Path.Value ?? "/";
            string? target = null;

            // Legacy/old-slug URLs found in crawl (sheet 2026-12-26):
            // 301 each to its live equivalent so old internal/external
            // links stop 404ing. Exact paths only, nothing else moves.
            var legacy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["/guides/find-reference-number"] = "/guides/how-to-find-an-electricity-reference-number",
                ["/guides/what-does-your-electricity-bill-mean"] = "/guides/how-to-read-your-electricity-bill",
                ["/tools/electricity-bill-calculator"] = "/bill-calculator",
                ["/tools/electricity-unit-price"] = "/unit-rates-tariff",
                ["/sui-gas-bill"] = "/",
                ["/solar-calculator"] = "/solar-savings-calculator",
                ["/per-unit-tariff"] = "/unit-rates-tariff",
                ["/peak-hours"] = "/peak-hours-guide",
                ["/k-electric-bill"] = "/kelectric-bill",
                ["/regions/punjab"] = "/punjab-electricity-bills",
                ["/regions/sindh"] = "/sindh-electricity-bills",
                ["/regions/kpk"] = "/kpk-electricity-bills",
                ["/regions/balochistan"] = "/balochistan-electricity-bills",
                ["/regions/kashmir-gb"] = "/kashmir-gb-electricity-bills",
            };
            if (legacy.TryGetValue(path.TrimEnd('/'), out var legacyTarget))
            {
                target = legacyTarget;
            }
            else if (request.Query.ContainsKey("hsLang")
                     && !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
                     && !path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
            {
                // Old HubSpot-style ?hsLang= links: drop the parameter,
                // keep any other query values, land on canonical URL.
                var kept = request.Query
                    .Where(q => !string.Equals(q.Key, "hsLang", StringComparison.OrdinalIgnoreCase))
                    .SelectMany(q => q.Value.Select(v =>
                        $"{Uri.EscapeDataString(q.Key)}={Uri.EscapeDataString(v ?? "")}"));
                var qs = string.Join("&", kept);
                context.Response.Redirect(
                    path.TrimEnd('/') is { Length: > 0 } clean ? clean + (qs.Length > 0 ? "?" + qs : "") : "/",
                    permanent: true);
                return;
            }

            if (string.Equals(path, "/Home", StringComparison.OrdinalIgnoreCase)
                || string.Equals(path, "/Home/Index", StringComparison.OrdinalIgnoreCase))
            {
                target = "/";
            }
            else if (path.Length > 1 && !HasExtension(path) && !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            {
                var normalized = path.TrimEnd('/');
                if (!string.Equals(normalized, path, StringComparison.Ordinal))
                {
                    target = normalized;
                }
                else if (path.Any(char.IsUpper))
                {
                    target = path.ToLowerInvariant();
                }
            }

            if (target is not null)
            {
                var query = request.Query.ContainsKey("hsLang") ? "" : request.QueryString.Value;
                context.Response.Redirect(target + query, permanent: true);
                return;
            }
        }

        await _next(context);
    }

    private static bool HasExtension(string path)
    {
        var lastSegment = path[(path.LastIndexOf('/') + 1)..];
        return lastSegment.Contains('.');
    }
}


/// <summary>
/// AB-01: the old test host (wapda-bills.duckdns.org) and www serve the
/// same app; every GET/HEAD on an alias host 301s path-and-query
/// preserving to apnabills.pk so Google indexes one host only.
/// POSTs pass through (a 301 would turn them into GETs and break the
/// bill check / admin login submit); their responses already carry
/// fixed-origin canonicals and private bill responses are noindex.
/// Unknown hosts/IPs are not redirected (aaPanel preview, health checks).
/// </summary>
public sealed class HostRedirectMiddleware
{
    private static readonly HashSet<string> AliasHosts =
        new(StringComparer.OrdinalIgnoreCase) { "www.apnabills.pk", "wapda-bills.duckdns.org" };

    private readonly RequestDelegate _next;

    public HostRedirectMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && AliasHosts.Contains(request.Host.Host))
        {
            context.Response.Redirect(
                SiteUrl.CanonicalOrigin + request.Path.Value + request.QueryString.Value,
                permanent: true);
            return;
        }

        await _next(context);
    }
}
