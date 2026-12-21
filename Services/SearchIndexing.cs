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
        // Live site (apnabills.pk, launched 2026-12-21): every public page
        // is indexable on every host. Only /admin (incl. the login page)
        // is never indexed. Private bill pages/PDFs set their own
        // noindex in BillController.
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
