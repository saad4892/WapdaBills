namespace WapdaBill.Services;

/// <summary>
/// Decides whether the current request must be kept out of search engines.
/// The site is live on apnabills.pk: all public pages are indexable.
/// Only /admin pages (including login) are never indexed; private bill
/// result/PDF/document responses carry their own noindex (BillController).
/// </summary>
public static class SearchIndexing
{
    public const string NoIndexItemKey = "NoIndex";

    public static bool ShouldNoIndex(HttpContext context, IConfiguration config)
    {
        // Live site (apnabills.pk, launched 2026-12-21): public pages are
        // indexable on the canonical host only (AB-02). Alias/unknown
        // public hosts are noindex as defense in depth behind the
        // HostRedirectMiddleware 301s; robots.txt/sitemap.xml stay
        // readable so crawlers can still fetch the directives.
        // /admin (incl. login) is never indexed on any host.
        // Preview fix (2026-12-23): behind the preview nginx vhost the app
        // sees Host=127.0.0.1 (local => indexable) while the public host
        // is wapda-bills.duckdns.org, so the meta robots said
        // "index, follow" even though nginx sent X-Robots-Tag noindex.
        // Read X-Forwarded-Host for THIS decision only. Do NOT add
        // XForwardedHost to ForwardedHeaders globally: Host would become
        // the duckdns alias and HostRedirectMiddleware would 301 the
        // preview to production. Production sends
        // X-Forwarded-Host: apnabills.pk, so it stays indexable.
        var forwardedHost = context.Request.Headers["X-Forwarded-Host"].FirstOrDefault();
        var host = !string.IsNullOrWhiteSpace(forwardedHost)
            ? forwardedHost.Split(',')[0].Trim().Split(':')[0]
            : context.Request.Host.Host;
        var canonicalOrLocal = SiteUrl.IsLocalHost(host)
            || string.Equals(host, SiteUrl.CanonicalHost, StringComparison.OrdinalIgnoreCase);
        if (!canonicalOrLocal
            && !context.Request.Path.StartsWithSegments("/robots.txt", StringComparison.OrdinalIgnoreCase)
            && !context.Request.Path.StartsWithSegments("/sitemap.xml", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Adds the X-Robots-Tag: noindex HTTP header to /admin responses only,
/// and records the decision in
/// HttpContext.Items["NoIndex"] so _Layout.cshtml renders the matching
/// &lt;meta name="robots"&gt; tag. Registered before UseStaticFiles so static
/// files under /admin are covered too.
/// </summary>
public sealed class NoIndexMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IConfiguration _config;

    public NoIndexMiddleware(RequestDelegate next, IConfiguration config)
    {
        _next = next;
        _config = config;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var noIndex = SearchIndexing.ShouldNoIndex(context, _config);
        context.Items[SearchIndexing.NoIndexItemKey] = noIndex;
        if (noIndex)
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
                return Task.CompletedTask;
            });
        }

        await _next(context);
    }
}
