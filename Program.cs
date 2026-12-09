using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PdfSharpCore.Fonts;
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
builder.Services.AddScoped<ContentSettingsService>();
builder.Services.AddControllersWithViews(options => options.Filters.AddService<SeoFilter>());
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/admin/login";
        options.AccessDeniedPath = "/admin/login";
        options.Cookie.Name = "wapda.admin";
        options.Cookie.HttpOnly = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ICaptchaSolver, TesseractCaptchaSolver>();
builder.Services.AddSingleton<PitcBillService>();
builder.Services.AddSingleton<BillPdfService>();
builder.Services.AddSingleton<GeminiProvider>();
builder.Services.AddScoped<AssistantKnowledgeService>();
builder.Services.AddScoped<AssistantConversationService>();

var app = builder.Build();

// Trust the reverse proxy's X-Forwarded-Proto/For headers (aaPanel nginx
// on the same host) so the app sees the real public scheme/host. This must
// run first: canonical/OG/sitemap URLs depend on it.
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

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
    await ContentSeeder.SeedAsync(db);
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
}

// Branded 404 page for unmatched routes (re-executes to /Home/NotFound;
// /api/* keeps its bare status code — see HomeController.NotFound).
app.UseStatusCodePagesWithReExecute("/Home/NotFound");

// Site-wide noindex while on the test domain (meta robots + X-Robots-Tag).
// Registered before UseStaticFiles so static files are covered too.
// Launch switch: Seo:AllowSearchIndexing in appsettings.json (see Services/SearchIndexing.cs).
app.UseMiddleware<NoIndexMiddleware>();

// 301 trailing-slash / upper-case / /Home aliases to the canonical URL.
app.UseMiddleware<CanonicalRedirectMiddleware>();

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
