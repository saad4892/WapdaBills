using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WapdaBill.Data;

namespace WapdaBill.Services;

public class SeoFilter : IAsyncActionFilter
{
    private readonly AppDbContext _db;

    public SeoFilter(AppDbContext db)
    {
        _db = db;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        await next();
        if (context.Controller is not Controller controller)
        {
            return;
        }

        // Robots is decided here, in one place. Noindex when the middleware
        // decided so (test domain, /admin) OR when the action asked for it
        // (personal bill pages, careers, error pages). The layout renders
        // ViewData["Robots"]; the header covers non-HTML responses too.
        var middlewareNoIndex = context.HttpContext.Items[SearchIndexing.NoIndexItemKey] is true;
        var actionRobots = controller.ViewData["Robots"] as string;
        var noIndex = middlewareNoIndex
            || string.Equals(actionRobots, "noindex, nofollow", StringComparison.OrdinalIgnoreCase);
        controller.ViewData["Robots"] = noIndex ? "noindex, nofollow" : "index, follow";
        if (noIndex)
        {
            context.HttpContext.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        }

        var settings = await _db.SiteSettings.FindAsync(1);
        if (settings is null)
        {
            return;
        }

        controller.ViewData["Title"] ??= settings.SiteTitle;
        controller.ViewData["Description"] ??= settings.MetaDescription;
        controller.ViewData["Keywords"] ??= settings.MetaKeywords;
    }
}
