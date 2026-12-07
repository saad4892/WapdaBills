namespace WapdaBill.Services;

/// <summary>
/// Decides whether the current request must be kept out of search engines.
///
/// The site currently runs on a TEST domain (wapda-bills.duckdns.org). Until it
/// moves to its real domain, every page is noindexed so Google never indexes
/// the test domain (which would cause duplicate-indexing problems at launch).
///
/// Rules, in order:
///   1. /admin pages are NEVER indexed, on any domain.
///   2. Any host matching Seo:NoIndexHosts (suffix match, e.g. "duckdns.org")
///      is NEVER indexed, even if the flag below is flipped.
///   3. Otherwise indexing follows Seo:AllowSearchIndexing (default false).
///
/// LAUNCH SWITCH (real domain): set Seo:AllowSearchIndexing to true — in
/// appsettings.json, or without a redeploy via the environment variable
/// Seo__AllowSearchIndexing=true in the systemd unit / env file. The test
/// domain stays noindexed either way because of rule 2.
/// </summary>
public static class SearchIndexing
{
    public const string NoIndexItemKey = "NoIndex";

    public static bool ShouldNoIndex(HttpContext context, IConfiguration config)
    {
        // Rule 1: admin pages are never indexed.
        if (context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Rule 2: test/staging hosts are never indexed, even if the flag is true.
        var host = context.Request.Host.Host;
        var noIndexHosts = config.GetSection("Seo:NoIndexHosts").Get<string[]>() ?? ["duckdns.org"];
        if (noIndexHosts.Any(suffix =>
                !string.IsNullOrWhiteSpace(suffix) &&
                host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        // Rule 3: default is noindex until the real-domain launch flips the flag.
        return !config.GetValue("Seo:AllowSearchIndexing", false);
    }
}

/// <summary>
/// Adds the X-Robots-Tag: noindex HTTP header to every response while the
/// site must stay out of search engines, and records the decision in
/// HttpContext.Items["NoIndex"] so _Layout.cshtml renders the matching
/// &lt;meta name="robots"&gt; tag. Registered before UseStaticFiles so static
/// files (images, PDFs) are covered too. Deliberately NOT done via
/// robots.txt disallow: a disallow would stop crawlers from ever seeing
/// these noindex signals, which would delay de-indexing.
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
