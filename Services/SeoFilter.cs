using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using WapdaBill.Data;

namespace WapdaBill.Services;

public class SeoFilter : IAsyncActionFilter
{
    private readonly AppDbContext _db;
    private readonly ContentSettingsService _content;
    private readonly IMemoryCache _cache;

    public SeoFilter(AppDbContext db, ContentSettingsService content, IMemoryCache cache)
    {
        _db = db;
        _content = content;
        _cache = cache;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        await next();
        if (context.Controller is not Controller controller)
        {
            return;
        }

        var middlewareNoIndex = context.HttpContext.Items[SearchIndexing.NoIndexItemKey] is true;
        var actionRobots = controller.ViewData["Robots"] as string;
        var noIndex = middlewareNoIndex
            || string.Equals(actionRobots, "noindex, nofollow", StringComparison.OrdinalIgnoreCase);
        controller.ViewData["Robots"] = noIndex ? "noindex, nofollow" : "index, follow";
        if (noIndex)
        {
            context.HttpContext.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        }

        // Per-page CMS meta/schema from the cached snapshot (AB-11).
        // AB-30: meta keywords no longer emitted (obsolete tag).
        var path = context.HttpContext.Request.Path.Value ?? "/";
        if (!path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase))
        {
            var metaTitle = _content.CmsField(path, "metatitle");
            if (!string.IsNullOrWhiteSpace(metaTitle))
                controller.ViewData["Title"] = metaTitle;
            var metaDesc = _content.CmsField(path, "metadescription");
            if (!string.IsNullOrWhiteSpace(metaDesc))
                controller.ViewData["Description"] = metaDesc;
            var clean = ContentSettingsService.CleanSchemaJson(_content.CmsField(path, "schema"));
            if (clean is not null)
            {
                // AB-17: strip CMS FAQPage nodes; built-in FAQPage comes
                // from the visible FAQs, a pasted one would duplicate it.
                clean = StripFaqPageNodes(clean);
                if (clean is not null) controller.ViewData["CmsSchema"] = clean;
            }
        }

        var settings = await _cache.GetOrCreateAsync("site-settings", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            return await _db.SiteSettings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == 1);
        });
        if (settings is not null)
        {
            controller.ViewData["Title"] ??= settings.SiteTitle;
            controller.ViewData["Description"] ??= settings.MetaDescription;
        }

        // AB-28: WebPage + breadcrumb fallback for indexable public pages
        // whose action set no schema of its own.
        if (!noIndex
            && controller.ViewData["JsonLd"] is not string
            && !path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/bill", StringComparison.OrdinalIgnoreCase)
            && !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            var origin = SiteUrl.Origin(context.HttpContext.Request);
            var url = SiteUrl.Canonical(context.HttpContext.Request);
            var name = controller.ViewData["Title"] as string ?? "Apna Bills";
            var description = controller.ViewData["Description"] as string ?? "";
            var crumbs = new List<(string, string)> { ("Home", origin + "/") };
            if (path != "/")
            {
                crumbs.Add((name.Split('|')[0].Trim(), url));
            }
            controller.ViewData["JsonLd"] = JsonLd.WebPage(origin, url, name, description, crumbs);
        }
    }

    private static string? StripFaqPageNodes(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            if (node is JsonObject obj)
            {
                if (IsFaqPage(obj)) return null;
                if (obj["@graph"] is JsonArray graph)
                {
                    for (var i = graph.Count - 1; i >= 0; i--)
                    {
                        if (graph[i] is JsonObject item && IsFaqPage(item)) graph.RemoveAt(i);
                    }
                    if (graph.Count == 0) return null;
                }
                return obj.ToJsonString();
            }
            if (node is JsonArray array)
            {
                for (var i = array.Count - 1; i >= 0; i--)
                {
                    if (array[i] is JsonObject item && IsFaqPage(item)) array.RemoveAt(i);
                }
                return array.Count == 0 ? null : array.ToJsonString();
            }
            return json;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsFaqPage(JsonObject obj) =>
        obj["@type"]?.GetValue<string>() == "FAQPage";
}
