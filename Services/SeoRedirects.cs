using System.Text.Json;

namespace WapdaBill.Services;

/// <summary>
/// Dogzora-style SEO Redirects (Saad 2026-12-21): admin-managed From -> To
/// rules, file-based in App_Data/seo-redirects.json (deploy excludes
/// App_Data, so rules survive deploys and the DB stays untouched).
/// Saving a rule makes it live immediately — the middleware reads the
/// same in-memory copy this service updates on every save.
/// </summary>
public class SeoRedirects
{
    private readonly IWebHostEnvironment _env;
    private static readonly object Gate = new();
    private List<Rule>? _cache;
    private DateTime _cacheStamp;

    public SeoRedirects(IWebHostEnvironment env) => _env = env;

    public class Rule
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("o");
        public string UpdatedAt { get; set; } = DateTime.UtcNow.ToString("o");
    }

    private string DataDir => Path.Combine(_env.ContentRootPath, "App_Data");
    private string StoreFile => Path.Combine(DataDir, "seo-redirects.json");

    private List<Rule> Load()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(StoreFile)) { _cache = new(); return _cache; }
                var stamp = File.GetLastWriteTimeUtc(StoreFile);
                if (_cache is not null && stamp == _cacheStamp) return _cache;
                _cache = JsonSerializer.Deserialize<List<Rule>>(File.ReadAllText(StoreFile)) ?? new();
                _cacheStamp = stamp;
                return _cache;
            }
            catch { return _cache ?? new(); }
        }
    }

    private void Save(List<Rule> rules)
    {
        Directory.CreateDirectory(DataDir);
        var tmp = StoreFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(rules, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, StoreFile, overwrite: true);
        _cache = rules;
        _cacheStamp = File.GetLastWriteTimeUtc(StoreFile);
    }

    public List<Rule> GetAll() => Load().OrderBy(r => r.From).ToList();

    /// <summary>Live lookup for the middleware. Path is matched
    /// case-insensitively, trailing slash ignored.</summary>
    public string? Match(string path)
    {
        var key = NormalizePath(path);
        if (key is null) return null;
        return Load().FirstOrDefault(r => r.From == key)?.To;
    }

    /// <summary>Normalize an admin-typed From value: accepts a full
    /// apnabills.pk URL or a plain path, returns "/some-path" or null.</summary>
    public static string? NormalizePath(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) return null;
        if (Uri.TryCreate(v, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            v = uri.AbsolutePath;
        var q = v.IndexOfAny(new[] { '?', '#' });
        if (q >= 0) v = v[..q];
        if (!v.StartsWith('/')) v = "/" + v;
        v = Uri.UnescapeDataString(v).TrimEnd('/');
        if (v.Length == 0) v = "/";
        return v.ToLowerInvariant();
    }

    /// <summary>Normalize an admin-typed To value: internal path or a
    /// full external http(s) URL. Returns null when invalid.</summary>
    public static string? NormalizeTarget(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0 || v.Contains(' ') || v.Contains('"') || v.Contains('<')) return null;
        if (Uri.TryCreate(v, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            // Own-domain full URLs become plain paths.
            if (uri.Host.Equals("apnabills.pk", StringComparison.OrdinalIgnoreCase)
                || uri.Host.Equals("www.apnabills.pk", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".duckdns.org", StringComparison.OrdinalIgnoreCase))
                return NormalizePath(uri.AbsolutePath) + (uri.Query.Length > 0 ? uri.Query : "");
            return v;
        }
        if (v.StartsWith("//")) return null;
        var path = NormalizePath(v);
        if (path is null) return null;
        var q = v.IndexOf('?');
        return q >= 0 ? path + v[q..] : path;
    }

    private string? Validate(string? fromRaw, string? toRaw, string? excludeId,
        out string from, out string to)
    {
        from = NormalizePath(fromRaw) ?? "";
        to = NormalizeTarget(toRaw) ?? "";
        if (from.Length == 0) return "Enter the From link (the old URL).";
        if (to.Length == 0) return "Enter a valid To link (a page path like /lesco-bill or a full https:// URL).";
        if (from == "/") return "The homepage (/) cannot be redirected.";
        if (from.StartsWith("/admin", StringComparison.Ordinal)
            || from.StartsWith("/api", StringComparison.Ordinal))
            return "Admin and API URLs cannot be redirected.";
        var toPath = NormalizePath(to);
        if (toPath == from) return "From and To are the same link — that would loop forever.";
        var rules = Load();
        var fromKey = from;
        if (rules.Any(r => r.From == fromKey && r.Id != excludeId))
            return $"A redirect for {from} already exists. Edit that one instead.";
        // Cycle check: follow the chain the new rule would create.
        var seen = new HashSet<string> { from };
        var next = toPath;
        while (next is not null)
        {
            if (!seen.Add(next)) return "This would create a redirect loop. Check the To link.";
            next = rules.FirstOrDefault(r => r.From == next && r.Id != excludeId) is { } hop
                ? NormalizePath(hop.To) : null;
        }
        return null;
    }

    public (bool Ok, string Error) Add(string? fromRaw, string? toRaw)
    {
        lock (Gate)
        {
            var error = Validate(fromRaw, toRaw, null, out var from, out var to);
            if (error is not null) return (false, error);
            var rules = Load().ToList();
            rules.Add(new Rule { From = from, To = to });
            Save(rules);
            return (true, "");
        }
    }

    public (bool Ok, string Error) Update(string id, string? fromRaw, string? toRaw)
    {
        lock (Gate)
        {
            var rules = Load().ToList();
            var rule = rules.FirstOrDefault(r => r.Id == id);
            if (rule is null) return (false, "That redirect no longer exists.");
            var error = Validate(fromRaw, toRaw, id, out var from, out var to);
            if (error is not null) return (false, error);
            rule.From = from;
            rule.To = to;
            rule.UpdatedAt = DateTime.UtcNow.ToString("o");
            Save(rules);
            return (true, "");
        }
    }

    public bool Delete(string id)
    {
        lock (Gate)
        {
            var rules = Load().ToList();
            var removed = rules.RemoveAll(r => r.Id == id) > 0;
            if (removed) Save(rules);
            return removed;
        }
    }
}

/// <summary>
/// Applies admin SEO redirects as permanent (301) redirects, immediately
/// on save. GET/HEAD only; /admin and /api are never redirected; the
/// original query string is kept when the target has none of its own.
/// Runs before the canonical-URL middleware so an admin rule wins.
/// </summary>
public sealed class SeoRedirectMiddleware
{
    private readonly RequestDelegate _next;
    private readonly SeoRedirects _redirects;

    public SeoRedirectMiddleware(RequestDelegate next, SeoRedirects redirects)
    {
        _next = next;
        _redirects = redirects;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && context.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodeReExecuteFeature>() is null)
        {
            var path = request.Path.Value ?? "/";
            if (!path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
                && !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
            {
                var target = _redirects.Match(path);
                if (target is not null)
                {
                    if (!target.Contains('?') && request.QueryString.HasValue)
                        target += request.QueryString.Value;
                    context.Response.Redirect(target, permanent: true);
                    return;
                }
            }
        }
        await _next(context);
    }
}
