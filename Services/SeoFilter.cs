using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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
        // (personal bill pages, error pages). The layout renders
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

        // Per-page CMS meta/schema (Admin -> CMS Pages -> Edit): filled
        // fields win over the page's shipped title/description; empty
        // fields change nothing. Schema is validated JSON only.
        var path = context.HttpContext.Request.Path.Value ?? "/";
        if (!path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
        {
            var prefix = ContentSettingsService.CmsKey(path, "");
            var cms = await _db.ContentSettings.AsNoTracking()
                .Where(setting => setting.Group == ContentSettingsService.CmsPageGroup
                                  && setting.Key.StartsWith(prefix))
                .ToDictionaryAsync(setting => setting.Key[prefix.Length..], setting => setting.Value);
            if (cms.TryGetValue("metatitle", out var metaTitle) && !string.IsNullOrWhiteSpace(metaTitle))
                controller.ViewData["Title"] = metaTitle;
            if (cms.TryGetValue("metadescription", out var metaDesc) && !string.IsNullOrWhiteSpace(metaDesc))
                controller.ViewData["Description"] = metaDesc;
            if (cms.TryGetValue("metakeywords", out var metaKeys) && !string.IsNullOrWhiteSpace(metaKeys))
                controller.ViewData["Keywords"] = metaKeys;
            if (cms.TryGetValue("schema", out var schema))
            {
                var clean = ContentSettingsService.CleanSchemaJson(schema);
                if (clean is not null) controller.ViewData["CmsSchema"] = clean;
            }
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
