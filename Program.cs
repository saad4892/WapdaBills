using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using PdfSharpCore.Fonts;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using WapdaBill.Data;
using WapdaBill.Services;

// Pin the PDF font (see PdfFontResolver): without this, PdfSharpCore falls
// back to whatever system font it finds first, which rendered Latin letters
// as boxes on the dev VM. Registered once, before any PDF is built.
GlobalFontSettings.FontResolver = new PdfFontResolver(
    Path.Combine(AppContext.BaseDirectory, "Fonts"));

var builder = WebApplication.CreateBuilder(args);

var dataDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data");
Directory.CreateDirectory(dataDirectory);
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? $"Data Source={Path.Combine(dataDirectory, "wapdabill.db")}";

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddScoped<SeoFilter>();
builder.Services.AddSingleton<AdminUsers>();
builder.Services.AddSingleton<BillReminders>();
builder.Services.AddSingleton<SeoRedirects>();
builder.Services.AddScoped<AdminAccessFilter>();
builder.Services.AddScoped<ContentSettingsService>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<SeoFilter>();
    options.Filters.AddService<AdminAccessFilter>();
});
// Persist DataProtection keys inside App_Data (preserved across deploys) so
// antiforgery tokens and the admin auth cookie survive restarts/redeploys.
// Without this, a login form opened before a deploy submits with a token the
// new process cannot validate -> 400 shown as the branded 404 page.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDirectory, "dp-keys")))
    .SetApplicationName("ApnaBills");
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/admin/login";
        options.AccessDeniedPath = "/admin/access-denied";
        options.Cookie.Name = "wapda.admin";
        options.Cookie.HttpOnly = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddMemoryCache();
// Per-IP rate limiting (2026-12-28 security): only the sensitive POST
// endpoints carrying [EnableRateLimiting] are throttled; normal page
// views / SEO crawlers are never limited.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.Headers.RetryAfter = "60";
        var isApi = context.HttpContext.Request.Path.StartsWithSegments("/api");
        context.HttpContext.Response.ContentType = isApi ? "application/json" : "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            isApi
                ? "{\"success\":false,\"error\":\"Too many requests. Please wait a minute and try again.\"}"
                : "Too many requests. Please wait a minute and try again.",
            cancellationToken);
    };
    options.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    options.AddPolicy("form", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
    options.AddPolicy("lookup", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
});

// Urdu pages: output real Urdu characters, not &#x...; entities.
builder.Services.Configure<WebEncoderOptions>(options =>
    options.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddHttpContextAccessor();
// AB-23: Brotli+gzip for text responses in the app itself, so HTML/CSS/JS
// transfer size does not depend on nginx being configured for it.
// (nginx will not re-compress an already-encoded response.)
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
    options.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
    options.Level = System.IO.Compression.CompressionLevel.Optimal);
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "image/svg+xml", "application/xml", "text/xml" });
});
builder.Services.AddSingleton<ICaptchaSolver, TesseractCaptchaSolver>();
builder.Services.AddSingleton<PitcBillService>();
builder.Services.AddSingleton<BillPdfService>();
builder.Services.AddSingleton<GeminiProvider>();
builder.Services.AddScoped<AssistantKnowledgeService>();
builder.Services.AddScoped<AssistantConversationService>();

var app = builder.Build();
ImageInfo.WebRootPath = app.Environment.WebRootPath;
// Seed real default card photos into server uploads (admin uploads override via CMS).
foreach (var folder in new[] { "tools-real", "guides-real", "regions-real", "pages-real", "faq-real" })
{
    var source = Path.Combine(app.Environment.WebRootPath, "img", folder);
    var target = Path.Combine(app.Environment.WebRootPath, "uploads", folder);
    if (Directory.Exists(source))
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            var dest = Path.Combine(target, Path.GetFileName(file));
            // Refresh the shipped default when a newer photo ships
            // (guides-real 2026-12-24: blurry defaults replaced).
            // Admin uploads use GUID filenames, so they are never
            // overwritten here; CMS URLs pointing at them still win.
            if (!File.Exists(dest)
                || new FileInfo(dest).Length != new FileInfo(file).Length)
            {
                File.Copy(file, dest, overwrite: true);
            }
        }
    }
}

// Trust the reverse proxy's X-Forwarded-Proto/For headers (aaPanel nginx
// on the same host) so the app sees the real public scheme/host. This must
// run first: canonical/OG/sitemap URLs depend on it.
var forwardedHeaders = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
};
// aaPanel nginx is the only thing that can reach the app port, so trust its
// X-Forwarded-Proto unconditionally (default loopback-only trust left the
// app generating http:// login redirect URLs behind the https site).
forwardedHeaders.KnownNetworks.Clear();
forwardedHeaders.KnownProxies.Clear();
app.UseForwardedHeaders(forwardedHeaders);

// AB-01: alias hosts (www, old duckdns test domain) 301 to apnabills.pk.
app.UseMiddleware<HostRedirectMiddleware>();

// AB-23: HSTS on the canonical HTTPS host only, one year, no
// includeSubDomains/preload (hard to reverse; subdomains are separate).
app.Use(async (context, next) =>
{
    // aaPanel nginx terminates TLS but may not pass X-Forwarded-Proto;
    // canonical host is HTTPS-only, so generated redirects stay https.
    if (string.Equals(context.Request.Host.Host, SiteUrl.CanonicalHost, StringComparison.OrdinalIgnoreCase))
    {
        context.Request.Scheme = "https";
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["Strict-Transport-Security"] = "max-age=31536000";
            return Task.CompletedTask;
        });
    }

    await next();
});

// Security headers + HTML cache policy (sheet 2026-12-26). CSP allows
// the site's own inline scripts/styles and https assets so nothing
// breaks; framing/object/base are locked down.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var h = context.Response.Headers;
        h.Remove("Pragma");
        h.Remove("Expires");
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        h["Content-Security-Policy"] =
            "default-src 'self'; script-src 'self' 'unsafe-inline' https:; " +
            "style-src 'self' 'unsafe-inline' https:; img-src 'self' data: https:; " +
            "font-src 'self' data: https:; connect-src 'self' https:; " +
            "frame-ancestors 'self'; base-uri 'self'; form-action 'self' https:; object-src 'none'";
        var path = context.Request.Path.Value ?? "/";
        var isPrivate = path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/bill-check", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/bill-result", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/assistant", StringComparison.OrdinalIgnoreCase);
        if (isPrivate)
        {
            h.CacheControl = "no-store";
        }
        else if (HttpMethods.IsGet(context.Request.Method)
                 && context.Response.StatusCode == StatusCodes.Status200OK
                 && (context.Response.ContentType?.Contains("text/html") ?? false))
        {
            // Short shared cache for public HTML; browsers revalidate
            // quickly so CMS edits still appear within a minute.
            h.CacheControl = "public, max-age=60, stale-while-revalidate=300";
        }
        return Task.CompletedTask;
    });
    await next();
});

app.UseResponseCompression();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();
    // BlogPosts gained a Heading (H1 override) column after the table was
    // created. EnsureCreated only builds missing tables, so add the column
    // to existing databases here. Fresh databases get it from the model.
    var connection = db.Database.GetDbConnection();
    var openedHere = connection.State == System.Data.ConnectionState.Closed;
    if (openedHere)
    {
        await connection.OpenAsync();
    }
    try
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('BlogPosts') WHERE name = 'Heading'";
        var hasHeading = Convert.ToInt64(await command.ExecuteScalarAsync()) > 0;
        if (!hasHeading)
        {
            command.CommandText = "ALTER TABLE \"BlogPosts\" ADD COLUMN \"Heading\" TEXT";
            await command.ExecuteNonQueryAsync();
        }
    }
    finally
    {
        if (openedHere)
        {
            await connection.CloseAsync();
        }
    }
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "ContactMessages" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_ContactMessages" PRIMARY KEY AUTOINCREMENT,
            "Name" TEXT NOT NULL,
            "Email" TEXT NOT NULL,
            "Message" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UserAgent" TEXT NULL
        );
        """);
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "ContentSettings" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_ContentSettings" PRIMARY KEY AUTOINCREMENT,
            "Group" TEXT NOT NULL,
            "Key" TEXT NOT NULL,
            "Value" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_ContentSettings_Group_Key" ON "ContentSettings" ("Group", "Key");
        """);
    // Dogzora-style Create New Page table (additive only, Saad 2026-12-16).
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "CmsCustomPages" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_CmsCustomPages" PRIMARY KEY AUTOINCREMENT,
            "PageName" TEXT NOT NULL, "Slug" TEXT NOT NULL, "PageHeading" TEXT NOT NULL,
            "PageType" TEXT NOT NULL, "IsActive" INTEGER NOT NULL,
            "PageImage" TEXT NULL, "PageImageAlt" TEXT NULL,
            "MetaTitle" TEXT NOT NULL, "MetaKeywords" TEXT NOT NULL,
            "MetaDescription" TEXT NOT NULL, "PageSchema" TEXT NOT NULL,
            "PublishedAt" TEXT NULL, "ReadMinutes" INTEGER NULL,
            "Description1" TEXT NOT NULL, "Description2" TEXT NOT NULL,
            "Description3" TEXT NOT NULL, "InfoOne" TEXT NOT NULL, "InfoTwo" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
        );
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CmsCustomPages_Slug" ON "CmsCustomPages" ("Slug");
        """);
    // Admin notifications bell (additive only, Saad 2026-12-16).
    await db.Database.ExecuteSqlRawAsync("""
        CREATE TABLE IF NOT EXISTS "AdminNotifications" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_AdminNotifications" PRIMARY KEY AUTOINCREMENT,
            "Action" TEXT NOT NULL, "Title" TEXT NOT NULL, "Url" TEXT NULL,
            "IsRead" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL
        );
        """);
    await ContentSeeder.SeedAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

// Branded 404 page for unmatched routes (re-executes to /Home/NotFound;
// /api/* keeps its bare status code — see HomeController.NotFound).
// ONLY 404: re-executing every error status turned e.g. an antiforgery 400
// on POST /admin/login into a misleading "This page does not exist".
app.UseStatusCodePages(async statusContext =>
{
    var http = statusContext.HttpContext;
    if (http.Response.StatusCode == StatusCodes.Status404NotFound
        && !http.Request.Path.StartsWithSegments("/api"))
    {
        var originalPath = http.Request.Path.Value;
        http.Features.Set<Microsoft.AspNetCore.Diagnostics.IStatusCodeReExecuteFeature>(
            new Microsoft.AspNetCore.Diagnostics.StatusCodeReExecuteFeature
            {
                OriginalPath = originalPath ?? "/",
                OriginalPathBase = http.Request.PathBase.Value ?? "",
                OriginalQueryString = http.Request.QueryString.HasValue ? http.Request.QueryString.Value : null,
            });
        http.Request.Path = "/Home/NotFound";
        http.Request.QueryString = QueryString.Empty;
        // Reset routing state so the re-execution actually matches
        // /Home/NotFound instead of replaying the original 404 endpoint.
        http.SetEndpoint(null);
        var routeValues = http.Features.Get<Microsoft.AspNetCore.Http.Features.IRouteValuesFeature>();
        if (routeValues is not null) routeValues.RouteValues = new Microsoft.AspNetCore.Routing.RouteValueDictionary();
        http.Response.Clear();
        http.Response.StatusCode = StatusCodes.Status404NotFound;
        await statusContext.Next(http);
    }
});

// Live site: public pages are indexable; only /admin gets noindex
// (meta robots + X-Robots-Tag). See Services/SearchIndexing.cs.
app.UseMiddleware<NoIndexMiddleware>();

// Admin SEO Redirects (Dogzora-style): From -> To rules from
// Admin -> SEO Redirects apply as 301 immediately on save.
app.UseMiddleware<SeoRedirectMiddleware>();

// 301 trailing-slash / upper-case / /Home aliases to the canonical URL.
app.UseMiddleware<CanonicalRedirectMiddleware>();

// CMS Active/Inactive (Dogzora-style): a built-in page switched Inactive
// in Admin -> CMS Pages returns 404 until switched back. Default (no row)
// is Active, so nothing changes until the admin toggles a page.
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? "/";
    if (HttpMethods.IsGet(context.Request.Method)
        && !path.StartsWith("/admin", StringComparison.OrdinalIgnoreCase)
        && !path.Contains('.'))
    {
        using var scope = app.Services.CreateScope();
        // AB-11: read the cached ContentSettings snapshot, not a fresh
        // DB query on every GET.
        var content = scope.ServiceProvider.GetRequiredService<ContentSettingsService>();
        if (!content.CmsIsActive(path))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
    }
    await next();
});

// Perf (2026-12-17): long cache for static assets. Versioned (?v=)
   // CSS/JS and fonts are immutable; images get 30 days (round 2: was a
   // week; WebP logos/hero are not in nginx's 60s static-extension rule,
   // so this header is what browsers actually see for them). HTML no-cache.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var path = ctx.Context.Request.Path.Value ?? "";
        var versioned = ctx.Context.Request.Query.ContainsKey("v");
        if (versioned || path.StartsWith("/fonts/", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        else if (path.StartsWith("/img/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("/lib/", StringComparison.OrdinalIgnoreCase))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=2592000";
    }
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
