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
    public static string Origin(HttpRequest request)
    {
        var host = request.Host.Host;
        var isLocal = string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "127.0.0.1", StringComparison.Ordinal)
            || string.Equals(host, "[::1]", StringComparison.Ordinal);
        var scheme = isLocal ? request.Scheme : "https";
        return $"{scheme}://{request.Host}";
    }

    public static string Canonical(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        if (path.Length > 1)
        {
            path = path.TrimEnd('/');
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
                var query = request.QueryString.Value;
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
