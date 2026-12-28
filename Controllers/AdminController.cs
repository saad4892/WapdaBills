using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

[Authorize]
public class AdminController : Controller
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;
    private readonly ContentSettingsService _content;
    private readonly AdminUsers _users;
    private readonly BillReminders _reminders;
    private readonly SeoRedirects _redirects;

    public AdminController(AppDbContext db, IConfiguration config, IWebHostEnvironment env, ContentSettingsService content, AdminUsers users, BillReminders reminders, SeoRedirects redirects)
    {
        _db = db;
        _config = config;
        _env = env;
        _content = content;
        _users = users;
        _reminders = reminders;
        _redirects = redirects;
    }

    // Notifications bell (Saad 2026-12-16): every add/update/delete
    // in admin writes one row; bell shows unread count.
    private async Task NotifyAsync(string action, string title, string? url = null)
    {
        _db.AdminNotifications.Add(new AdminNotification
        {
            Action = action, Title = $"{AdminUsers.DisplayName(User)}: {title}", Url = url,
            IsRead = false, CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
    }

    [HttpGet("/admin/notifications")]
    public async Task<IActionResult> Notifications()
    {
        ViewData["Title"] = "Notifications";
        var rows = await _db.AdminNotifications.AsNoTracking()
            .OrderByDescending(n => n.CreatedAt).Take(200).ToListAsync();
        ViewBag.Unread = rows.Count(n => !n.IsRead);
        return View(rows);
    }

    [HttpPost("/admin/notifications/read-all")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NotificationsReadAll()
    {
        var unread = await _db.AdminNotifications.Where(n => !n.IsRead).ToListAsync();
        foreach (var n in unread) n.IsRead = true;
        await _db.SaveChangesAsync();
        TempData["Saved"] = "All notifications marked as read.";
        return RedirectToAction(nameof(Notifications));
    }

    [HttpPost("/admin/notifications/read/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NotificationRead(int id)
    {
        var row = await _db.AdminNotifications.FindAsync(id);
        if (row is not null) { row.IsRead = true; await _db.SaveChangesAsync(); }
        return RedirectToAction(nameof(Notifications));
    }

    [HttpPost("/admin/notifications/clear")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NotificationsClear()
    {
        var rows = await _db.AdminNotifications.ToListAsync();
        _db.AdminNotifications.RemoveRange(rows);
        await _db.SaveChangesAsync();
        TempData["Saved"] = "Notifications cleared.";
        return RedirectToAction(nameof(Notifications));
    }

    [HttpGet("/admin")]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Dashboard";
        // Issue 13: every count on the Desk is computed, never hardcoded —
        // the old hardcoded "24 pages" was wrong (there are 48).
        ViewBag.Guides = await _db.BlogPosts.CountAsync();
        ViewBag.PublishedGuides = await _db.BlogPosts.CountAsync(post => post.IsPublished);
        var pages = PageDefs();
        ViewBag.Pages = pages.Count;
        ViewBag.Tools = ToolImageItems().Count;
        ViewBag.ContentFields = AdminHelp.VisibleTotalFields;
        ViewBag.FaqCount = pages.Sum(page => _content.PageFaqs(page.Url).Count);
        ViewBag.Messages = await _db.ContactMessages.CountAsync();
        ViewBag.MediaFiles = MediaFiles().Count;
        ViewBag.PagesByType = pages.GroupBy(page => PageTypeLabel(page.Kind))
            .Select(g => new { Label = g.Key, Count = g.Count() }).ToList();
        ViewBag.CustomPages = await _db.CmsCustomPages.CountAsync();
        var weekAgo = DateTime.UtcNow.Date.AddDays(-6);
        var editRows = await _db.ContentSettings
            .Where(setting => setting.Group != AdminUndo.Group && setting.UpdatedAt >= weekAgo)
            .Select(setting => setting.UpdatedAt).ToListAsync();
        ViewBag.EditsByDay = Enumerable.Range(0, 7).Select(i =>
        {
            var day = weekAgo.AddDays(i);
            return new { Label = day.ToString("ddd"), Count = editRows.Count(t => t.Date == day) };
        }).ToList();
        ViewBag.RecentActivity = _users.Activity(8);
        ViewBag.RecentEdits = await _db.ContentSettings
            .Where(setting => setting.Group != AdminUndo.Group)
            .OrderByDescending(setting => setting.UpdatedAt)
            .Take(8)
            .ToListAsync();
        return View();
    }

    // Site Content screen removed (Saad 2026-12-16): every page manages
    // its own sections inside its CMS edit screen. Only Header/Footer/
    // Brand (shared by all pages) keeps its own screen.
    [HttpGet("/admin/content")]
    public IActionResult ContentGroups() => Redirect("/admin/pages");

    [HttpGet("/admin/content/{group}")]
    public async Task<IActionResult> ContentGroup(string group)
    {
        if (!string.Equals(group, "brand", StringComparison.OrdinalIgnoreCase))
        {
            return Redirect("/admin/pages");
        }
        var def = ContentDefaults.FindGroup(group);
        if (def is null)
        {
            return NotFound();
        }

        ViewData["Title"] = def.Title;
        ViewBag.BrandName = _content.Get("brand", "name", "Apna Bills");
        ViewBag.BrandTagline = _content.Get("brand", "tagline", "Pakistan electricity lookup");
        ViewBag.BrandLogo = _content.Get("brand", "logo", "");
        ViewBag.BrandLogoAlt = _content.Get("brand", "logo.alt", "Apna Bills logo");
        var stored = await _db.ContentSettings
            .Where(setting => setting.Group == def.Id)
            .ToDictionaryAsync(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);
        var form = new ContentGroupForm
        {
            Group = def.Id,
            Title = def.Title,
            Description = def.Description,
            // Issue 1/15: duplicate fields (edited in Admin → Pages) and the
            // locked admin-menu labels are not rendered as inputs; their
            // stored data stays untouched. The MovedNote explains where
            // those things are edited now.
            MovedNote = AdminHelp.GroupMovedNote(def.Id),
            PreviewUrl = AdminHelp.GroupPreviewUrl(def.Id),
            Undo = LoadUndo(AdminUndo.ContentScope(def.Id)),
            Fields = def.Fields
                .Where(field => !AdminHelp.IsHiddenField(def.Id, field.Key))
                .Select(field => new ContentFieldForm
                {
                    Key = field.Key,
                    Label = field.Label,
                    Value = stored.TryGetValue(field.Key, out var value) ? value : field.Default,
                    Multiline = field.Multiline,
                    Rows = field.Rows,
                    Optional = field.Optional,
                    Hint = field.Hint,
                    RichText = AdminHelp.IsRichTextField(def.Id, field.Key),
                    HelpText = AdminHelp.FieldHelp(def.Id, field.Key),
                    CharLimit = AdminHelp.CharLimit(def.Id, field.Key),
                }).ToList(),
        };
        return View(form);
    }

    // Header / Brand card (Saad 2026-12-16): logo/icon upload, site
    // name and the tagline/description under it — bound to the front
    // header (and footer/favicon). Logo file goes to /uploads on the
    // server; only its URL + alt text are stored in the database.
    [HttpPost("/admin/content/brand/header")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BrandHeader(string? siteName, string? tagline,
        string? logoAlt, IFormFile? logo, bool removeLogo)
    {
        siteName = (siteName ?? "").Trim();
        tagline = (tagline ?? "").Trim();
        logoAlt = (logoAlt ?? "").Trim();
        if (siteName.Length == 0 || tagline.Length == 0)
        {
            TempData["MediaError"] = "Site name and tagline are both required.";
            return RedirectToAction(nameof(ContentGroup), new { group = "brand" });
        }

        string? newLogo = null;
        if (logo is not null && logo.Length > 0)
        {
            var (path, error) = await SaveImageAsync(logo);
            if (error is not null)
            {
                TempData["MediaError"] = error;
                return RedirectToAction(nameof(ContentGroup), new { group = "brand" });
            }
            newLogo = path;
        }

        await SnapshotAsync(AdminUndo.ContentScope("brand"), "Header / Brand",
            new[] { ("brand", "name"), ("brand", "tagline"), ("brand", "logo"), ("brand", "logo.alt") });
        var now = DateTime.UtcNow;
        await UpsertContentAsync("brand", "name", siteName, now);
        await UpsertContentAsync("brand", "tagline", tagline, now);
        await UpsertContentAsync("brand", "logo.alt",
            logoAlt.Length > 0 ? logoAlt : siteName + " logo", now);
        if (removeLogo) await UpsertContentAsync("brand", "logo", "", now);
        else if (newLogo is not null) await UpsertContentAsync("brand", "logo", newLogo, now);
        await _db.SaveChangesAsync();
        await NotifyAsync("Updated", "Header / Brand updated (logo, site name, tagline)", "/admin/content/brand");
        TempData["Saved"] = "Header / Brand saved — site name, tagline and logo are live in the front header.";
        return RedirectToAction(nameof(ContentGroup), new { group = "brand" });
    }

    [HttpPost("/admin/content/{group}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContentGroup(string group, ContentGroupForm input)
    {
        var def = ContentDefaults.FindGroup(group);
        if (def is null)
        {
            return NotFound();
        }

        ViewData["Title"] = def.Title;
        input.Group = def.Id;
        input.Title = def.Title;
        input.Description = def.Description;
        input.MovedNote = AdminHelp.GroupMovedNote(def.Id);
        input.PreviewUrl = AdminHelp.GroupPreviewUrl(def.Id);
        input.Undo = LoadUndo(AdminUndo.ContentScope(def.Id));
        // Hidden duplicate fields are never rendered; if a stale form posts
        // one anyway, ignore it so the canonical place stays the only writer.
        input.Fields = input.Fields
            .Where(field => !AdminHelp.IsHiddenField(def.Id, field.Key))
            .ToList();
        foreach (var field in input.Fields)
        {
            var fieldDef = def.Fields.FirstOrDefault(f => string.Equals(f.Key, field.Key, StringComparison.Ordinal));
            if (fieldDef is null)
            {
                continue;
            }

            field.Label = fieldDef.Label;
            field.Multiline = fieldDef.Multiline;
            field.Rows = fieldDef.Rows;
            field.Optional = fieldDef.Optional;
            field.Hint = fieldDef.Hint;
            field.RichText = AdminHelp.IsRichTextField(def.Id, field.Key);
            field.HelpText = AdminHelp.FieldHelp(def.Id, field.Key);
            field.CharLimit = AdminHelp.CharLimit(def.Id, field.Key);
            // Empty form values bind as null; treat them as empty so the
            // required check below reports them instead of throwing.
            var value = (field.Value ?? "").Trim();
            field.Value = value;
            // Optional fields (e.g. a Body/Article field) may be left blank —
            // empty means "show nothing on the page". Every other field is
            // required, so a blank one blocks the save.
            if (value.Length == 0 && !field.Optional)
            {
                ModelState.AddModelError($"Fields[{input.Fields.IndexOf(field)}].Value", $"{field.Label} is required.");
            }
        }

        if (!ModelState.IsValid)
        {
            return View(input);
        }

        // Issue 9: snapshot the previous values first, so "Undo last save"
        // can bring them back. One level, per group.
        await SnapshotAsync(
            AdminUndo.ContentScope(def.Id),
            $"{def.Title} (Site content)",
            input.Fields.Select(field => (def.Id, field.Key)));

        var now = DateTime.UtcNow;
        foreach (var field in input.Fields)
        {
            var fieldDef = def.Fields.FirstOrDefault(f => string.Equals(f.Key, field.Key, StringComparison.Ordinal));
            if (fieldDef is null)
            {
                continue;
            }

            var row = await _db.ContentSettings
                .FirstOrDefaultAsync(setting => setting.Group == def.Id && setting.Key == field.Key);
            if (row is null)
            {
                _db.ContentSettings.Add(new ContentSetting
                {
                    Group = def.Id,
                    Key = field.Key,
                    Value = field.Value ?? "",
                    UpdatedAt = now,
                });
            }
            else
            {
                row.Value = field.Value ?? "";
                row.UpdatedAt = now;
            }
        }

        await _db.SaveChangesAsync();
        await NotifyAsync("Updated", $"{def.Title} updated", $"/admin/content/{def.Id}");
        TempData["Saved"] = $"{def.Title} saved.";
        return RedirectToAction(nameof(ContentGroup), new { group = def.Id });
    }

    // -- Pages (simple per-page form, Saad 2026-12-11): one DISCO bill page
    // or tool page, six fields only — Title, Meta description, Page name,
    // Page URL (read-only), Hero section image, Body. The advanced
    // ContentGroups forms stay as they are; this is the easy way to edit a
    // single page. A blank value means "use the shipped text", so clearing a
    // field reverts the page. DISCO titles/descriptions were hardcoded in
    // DiscoSeo; the landing page now reads these keys first (DiscoSeo is the
    // fallback), so the form can change them without a deploy.
    private static readonly IReadOnlyDictionary<string, string> ToolPageGroups =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["bill-calculator"] = "tools.bill",
            ["peak-hours-guide"] = "tools.peak",
            ["unit-rates-tariff"] = "tools.tariff",
            ["appliance-electricity-calculator"] = "tools.appliance",
            ["solar-savings-calculator"] = "tools.solar",
            ["late-payment-surcharge-calculator"] = "tools.surcharge",
            ["meter-reading-calculator"] = "tools.meter",
            ["find-your-disco"] = "tools.finder",
            ["sanctioned-load-calculator"] = "tools.load",
            ["reference-number-validator"] = "tools.reference",
            ["bill-comparison"] = "tools.compare",
        };

    private List<PageDef> PageDefs()
    {
        var pages = new List<PageDef>();
        foreach (var link in SiteNav.DiscoLandings)
        {
            var code = link.CompanyCode ?? (link.Href == "/ajked-bill" ? "ajked" : null);
            if (code is null)
            {
                continue;
            }

            var company = DiscoCatalog.Find(code);
            pages.Add(new PageDef(
                "disco", code,
                company?.ShortName ?? "AJKED",
                link.Href, "providers",
                $"disco.{code}.seo.title",
                $"disco.{code}.seo.description",
                $"nav.disco.{code}.title",
                $"disco.{code}.hero",
                $"disco.{code}.body"));
        }

        foreach (var link in SiteNav.ToolLinks)
        {
            var slug = ContentSettingsService.ToolSlugFor(link);
            if (slug is null || !ToolPageGroups.TryGetValue(slug, out var group))
            {
                continue;
            }

            pages.Add(new PageDef(
                "tool", slug,
                link.Title,
                link.Href, group,
                "seo.title", "description", "title", "hero", "body"));
        }

        // Homepage — no 6-field form, only the FAQs section at the bottom.
        pages.Add(new PageDef("home", "home", "Homepage", "/", "", "", "", "", "", "", HasFields: false));

        // Hub pages — no 6-field form, only the FAQs section at the bottom.
        foreach (var (slug, title) in new[]
                 {
                     ("tools", "Calculators & Utilities"),
                     ("offices", "Offices"),
                     ("resources", "Resources"),
                     ("regions", "Regions"),
                     ("support", "Support"),
                     ("guides", "Guides")
                 })
        {
            pages.Add(new PageDef("hub", slug, title, "/" + slug, "", "", "", "", "", "", HasFields: false));
        }

        // Region pages — one per region landing, so each region page gets
        // its own FAQs section at the bottom (Saad 2026-12-11).
        foreach (var link in SiteNav.RegionLandings)
        {
            pages.Add(new PageDef("region", link.Href.Trim('/'), link.Title, link.Href, "", "", "", "", "", "", HasFields: false));
        }

        // Info / legal pages — full CMS form + their own section fields.
        foreach (var (slug, title) in new[]
                 {
                     ("about-us", "About Us"), ("privacy-policy", "Privacy Policy"),
                     ("terms-and-conditions", "Terms & Conditions"), ("disclaimer", "Legal Disclaimer"),
                     ("contact-us", "Contact Us"), ("faqs", "FAQs"),
                     ("how-to-check-bill", "How to Check Bill"), ("online-bill-payment", "Online Bill Payment"),
                     ("complaint-helpline", "Complaint Helpline"), ("find-number", "Find Reference Number"),
                     ("assistant", "AI Bill Assistant")
                 })
        {
            pages.Add(new PageDef("page", slug, title, "/" + slug, "", "", "", "", "", "", HasFields: false));
        }

        // Guides — one per published blog post, so a guide created later
        // automatically gets the FAQs section. (Only published guides are
        // served on the front end, so only they are listed here.)
        foreach (var post in _db.BlogPosts.Where(p => p.IsPublished).OrderBy(p => p.Title).ToList())
        {
            pages.Add(new PageDef("guide", post.Slug, post.Title, "/guides/" + post.Slug, "", "", "", "", "", "", HasFields: false));
        }

        return pages;
    }

    private PageDef? FindPageOrCustom(string kind, string id)
    {
        if (string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(id, out var customId))
        {
            var custom = _db.CmsCustomPages.AsNoTracking().FirstOrDefault(c => c.Id == customId);
            return custom is null ? null
                : new PageDef("custom", id, custom.PageName, "/" + custom.Slug, "", "", "", "", "", "", HasFields: false);
        }
        return FindPage(kind, id);
    }

    private PageDef? FindPage(string kind, string id) =>
        PageDefs().FirstOrDefault(page =>
            string.Equals(page.Kind, kind, StringComparison.OrdinalIgnoreCase)
            && string.Equals(page.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Shipped text for a page field: the value the page shows today.</summary>
    private string PageFallback(PageDef page, string field)
    {
        if (page.Kind == "disco")
        {
            var link = SiteNav.DiscoLandings.FirstOrDefault(l => l.Href == page.Url);
            var seo = DiscoSeo.Find(page.Id);
            var company = DiscoCatalog.Find(page.Id);
            return field switch
            {
                "title" => seo?.SeoTitle ?? link?.Title ?? "",
                "meta" => seo?.SeoDescription
                    ?? (company is null
                        ? $"{link?.Title}. {link?.Description}. Check and open your electricity bill online in Pakistan."
                        : $"Check {company.ShortName} ({company.FullName}) electricity bills online. Coverage: {_content.DiscoCoverage(company)}."),
                "pagename" => link?.Title ?? "",
                _ => "",
            };
        }

        return ContentDefaults.FindField(page.Group, field switch
        {
            "title" => page.TitleKey,
            "meta" => page.MetaKey,
            "pagename" => page.PageNameKey,
            _ => page.BodyKey,
        })?.Default ?? "";
    }


    // -- Dogzora CMS helpers (Saad 2026-12-16) ------------------------------
    private static string PageTypeLabel(string kind) => kind switch
    {
        "disco" => "DISCO Bill Page", "tool" => "Tool / Calculator", "home" => "Homepage",
        "hub" => "Hub Page", "region" => "Region Page", "guide" => "Guide / Blog",
        "page" => "Info Page", "custom" => "Custom Page", _ => kind,
    };

    private string Cms(string url, string field) => _content.CmsField(url, field);

    /// <summary>Section fields belonging to this page, edited in the same
    /// screen. Existing ContentSettings coordinates — front reads same rows.</summary>
    private List<SectionFieldForm> PageSectionFields(PageDef page)
    {
        var wanted = new List<(string Group, Func<string, bool> Match)>();
        switch (page.Kind)
        {
            case "home":
                wanted.Add(("home", k => !k.StartsWith("seo.", StringComparison.Ordinal)));
                wanted.Add(("sections", k => !k.Contains("faq", StringComparison.OrdinalIgnoreCase)));
                break;
            case "disco":
                var code = page.Id == "ajked" ? "ajk" : page.Id;
                wanted.Add(("providers", k =>
                    (k.StartsWith($"disco.{code}.", StringComparison.Ordinal)
                     && !k.EndsWith(".body", StringComparison.Ordinal)
                     && !k.Contains(".seo.", StringComparison.Ordinal)
                     && !k.EndsWith(".hero", StringComparison.Ordinal)
                     && !k.EndsWith(".hero.alt", StringComparison.Ordinal))
                    || (k.StartsWith($"nav.disco.{page.Id}.", StringComparison.Ordinal)
                        && !k.EndsWith(".title", StringComparison.Ordinal))));
                break;
            case "tool":
                wanted.Add((page.Group, k => k is not ("body" or "seo.title" or "description" or "title" or "hero" or "hero.alt")
                                             && !k.StartsWith("faq.", StringComparison.Ordinal)));
                break;
            case "hub" when page.Id == "tools":
                wanted.Add(("tools.hub", _ => true)); break;
            case "hub" when page.Id == "regions":
                wanted.Add(("regions", k => k.StartsWith("region.", StringComparison.Ordinal))); break;
            case "hub" when page.Id == "offices":
                wanted.Add(("faqs", k => k.StartsWith("offices.", StringComparison.Ordinal))); break;
            case "hub" when page.Id == "resources":
                wanted.Add(("faqs", k => k.StartsWith("resources.", StringComparison.Ordinal))); break;
            case "hub" when page.Id == "guides":
                wanted.Add(("legal", k => k.StartsWith("guides.index.", StringComparison.Ordinal))); break;
            case "region":
                var region = page.Id.Replace("-electricity-bills", "", StringComparison.Ordinal);
                wanted.Add(("regions", k => k.StartsWith($"hub.{region}.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "faqs":
                wanted.Add(("faqs", k => k is "faq.eyebrow" or "faq.heading" or "faq.lead")); break;
            case "page" when page.Id == "find-number":
                wanted.Add(("faqs", k => k.StartsWith("find.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "about-us":
                wanted.Add(("legal", k => k.StartsWith("legal.about.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "privacy-policy":
                wanted.Add(("legal", k => k.StartsWith("legal.privacy.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "terms-and-conditions":
                wanted.Add(("legal", k => k.StartsWith("legal.terms.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "disclaimer":
                wanted.Add(("legal", k => k.StartsWith("legal.disclaimer.", StringComparison.Ordinal))); break;
            case "page" when page.Id == "contact-us":
                wanted.Add(("legal", k => k.StartsWith("legal.contact.", StringComparison.Ordinal)
                                          || k.StartsWith("contact.", StringComparison.Ordinal))); break;
        }
        var fields = new List<SectionFieldForm>();
        foreach (var (group, match) in wanted)
        {
            var def = ContentDefaults.FindGroup(group);
            if (def is null) continue;
            foreach (var field in def.Fields.Where(f => match(f.Key) && !AdminHelp.IsHiddenField(group, f.Key)))
            {
                fields.Add(new SectionFieldForm
                {
                    Group = group, Key = field.Key, Label = field.Label,
                    Value = _content.Get(group, field.Key, field.Default),
                    Multiline = field.Multiline, Rows = field.Rows,
                    RichText = AdminHelp.IsRichTextField(group, field.Key),
                    Hint = field.Hint,
                });
            }
        }
        return fields;
    }

    private DateTime? PageUpdatedAt(PageDef page)
    {
        var rows = _db.ContentSettings.AsNoTracking()
            .Where(setting =>
                (setting.Group == ContentSettingsService.CmsPageGroup
                 && setting.Key.StartsWith(ContentSettingsService.NormalizePageUrl(page.Url) + "."))
                || (setting.Group == ContentSettingsService.PageFaqsGroup
                    && setting.Key == ContentSettingsService.NormalizePageUrl(page.Url))
                || (page.Group.Length > 0 && setting.Group == page.Group))
            .Select(setting => (DateTime?)setting.UpdatedAt).ToList();
        return rows.Count == 0 ? null : rows.Max();
    }

    [HttpGet("/admin/pages")]
    public IActionResult Pages(string? kind)
    {
        ViewData["Title"] = "CMS Pages";
        ViewBag.Kind = kind ?? "";
        var rows = PageDefs()
            .Where(page => string.IsNullOrWhiteSpace(kind)
                           || string.Equals(page.Kind, kind, StringComparison.OrdinalIgnoreCase))
            .Select(page => new CmsPageRow(
                page.Kind, page.Id,
                string.IsNullOrWhiteSpace(Cms(page.Url, "name")) ? page.DisplayName : Cms(page.Url, "name"),
                page.HasFields ? PageFallback(page, "pagename") : page.DisplayName,
                PageTypeLabel(page.Kind), page.Url,
                page.Kind == "guide"
                    ? _db.BlogPosts.Where(b => b.Slug == page.Id).Select(b => b.IsPublished).FirstOrDefault()
                    : _content.CmsIsActive(page.Url),
                _content.PageFaqs(page.Url).Count,
                page.Kind == "guide"
                    ? _db.BlogPosts.Where(b => b.Slug == page.Id).Select(b => (DateTime?)b.UpdatedAt).FirstOrDefault()
                    : PageUpdatedAt(page),
                false))
            .ToList();
        if (string.IsNullOrWhiteSpace(kind) || string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase))
        {
            rows.AddRange(_db.CmsCustomPages.AsNoTracking().OrderByDescending(c => c.UpdatedAt).ToList()
                .Select(c => new CmsPageRow("custom", c.Id.ToString(), c.PageName,
                    string.IsNullOrWhiteSpace(c.PageHeading) ? c.PageName : c.PageHeading,
                    c.PageType, "/" + c.Slug, c.IsActive,
                    _content.PageFaqs("/" + c.Slug).Count, c.UpdatedAt, true)));
        }
        return View(rows);
    }

    // -- FAQs Manager (Phase 1 rebuild): every page and its FAQ count in
    // one place; editing itself stays on the page form (one canonical
    // writer, same pagefaqs rows the front end reads).
    // FAQs live inside each page's edit screen now (AddFaqs action).
    [HttpGet("/admin/faqs")]
    public IActionResult Faqs() => Redirect("/admin/pages");

    // -- Contact Messages: the ContactMessages table existed but had no
    // admin screen; visitors' contact-form messages now show here.
    [HttpGet("/admin/messages")]
    public async Task<IActionResult> Messages()
    {
        ViewData["Title"] = "Contact Messages";
        var messages = await _db.ContactMessages
            .OrderByDescending(message => message.CreatedAt)
            .ToListAsync();
        return View(messages);
    }

    [HttpPost("/admin/messages/delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteMessage(int id)
    {
        var message = await _db.ContactMessages.FindAsync(id);
        if (message is not null)
        {
            _db.ContactMessages.Remove(message);
            await _db.SaveChangesAsync();
            await NotifyAsync("Deleted", "Contact message deleted", "/admin/messages");
            TempData["Saved"] = "Message deleted.";
        }

        return RedirectToAction(nameof(Messages));
    }

    // -- Media / Images: every uploaded image lives as a file on the
    // server under wwwroot/uploads (older uploads under wwwroot/media);
    // the database only stores the URL. This screen lists both folders,
    // uploads new images to /uploads, and can delete a file.
    private List<MediaFileItem> MediaFiles()
    {
        var items = new List<MediaFileItem>();
        foreach (var (folder, legacy) in new[] { ("uploads", false), ("media", true) })
        {
            var dir = System.IO.Path.Combine(_env.WebRootPath, folder);
            if (!Directory.Exists(dir))
            {
                continue;
            }

            foreach (var file in new DirectoryInfo(dir).EnumerateFiles())
            {
                if (file.Extension.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" or ".svg")
                {
                    items.Add(new MediaFileItem(
                        $"/{folder}/{file.Name}", file.Name, file.Length, file.LastWriteTimeUtc, legacy,
                        _content.Get("mediaalt", file.Name, "")));
                }
            }
        }

        return items.OrderByDescending(item => item.ModifiedUtc).ToList();
    }


    // -- Bill Reminders (Saad 2026-12-17): popup signups + popup settings.
    // Email sending is NOT set up yet; this screen only collects/manages.
    [HttpGet("/admin/reminders")]
    public IActionResult Reminders(string? q)
    {
        ViewData["Title"] = "Bill Reminders";
        var all = _reminders.GetAll();
        if (!string.IsNullOrWhiteSpace(q))
            all = all.Where(x => x.Email.Contains(q, StringComparison.OrdinalIgnoreCase)
                || x.Reference.Contains(q)).ToList();
        ViewBag.Settings = _reminders.GetSettings();
        ViewBag.Query = q ?? "";
        ViewBag.Total = _reminders.GetAll().Count;
        return View(all);
    }

    [HttpPost("/admin/reminders/settings")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReminderSettings(bool enabled, int delaySeconds, int scrollPercent,
        int suppressDays, string? heading, string? subText, string? buttonText)
    {
        _reminders.SaveSettings(new BillReminders.Settings
        {
            Enabled = enabled, DelaySeconds = delaySeconds, ScrollPercent = scrollPercent,
            SuppressDays = suppressDays, Heading = heading ?? "", SubText = subText ?? "",
            ButtonText = buttonText ?? ""
        });
        await NotifyAsync("Updated", "Bill Reminder popup settings updated", "/admin/reminders");
        TempData["Saved"] = "Popup settings saved.";
        return Redirect("/admin/reminders");
    }

    [HttpPost("/admin/reminders/delete/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReminderDelete(string id)
    {
        if (_reminders.Delete(id))
        {
            await NotifyAsync("Deleted", "Bill reminder signup deleted", "/admin/reminders");
            TempData["Saved"] = "Signup deleted.";
        }
        return Redirect("/admin/reminders");
    }

    [HttpGet("/admin/reminders/export")]
    public IActionResult ReminderExport()
    {
        var sb = new System.Text.StringBuilder("Email,Reference,Source,Signed up (UTC)\n");
        foreach (var x in _reminders.GetAll())
            sb.AppendLine($"\"{x.Email}\",\"{x.Reference}\",\"{x.Source}\",\"{x.CreatedAt}\"");
        return File(System.Text.Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", "bill-reminders.csv");
    }

    // -- SEO Redirects (Saad 2026-12-21, Dogzora-style): From -> To
    // rules apply on the front site as 301 immediately on save.
    // File-based (App_Data/seo-redirects.json); DB untouched.
    [HttpGet("/admin/redirects")]
    public IActionResult Redirects(string? edit)
    {
        ViewData["Title"] = "SEO Redirects";
        ViewBag.EditId = edit ?? "";
        return View(_redirects.GetAll());
    }

    [HttpPost("/admin/redirects/add")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RedirectAdd(string? from, string? to)
    {
        var (ok, error) = _redirects.Add(from, to);
        if (ok)
        {
            await NotifyAsync("Added", $"SEO redirect added: {from} -> {to}", "/admin/redirects");
            TempData["Saved"] = "Redirect saved — it is live on the website now (301).";
        }
        else TempData["Error"] = error;
        return Redirect("/admin/redirects");
    }

    [HttpPost("/admin/redirects/edit/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RedirectEdit(string id, string? from, string? to)
    {
        var (ok, error) = _redirects.Update(id, from, to);
        if (ok)
        {
            await NotifyAsync("Updated", $"SEO redirect updated: {from} -> {to}", "/admin/redirects");
            TempData["Saved"] = "Redirect updated — live on the website now (301).";
        }
        else TempData["Error"] = error;
        return Redirect("/admin/redirects");
    }

    [HttpPost("/admin/redirects/delete/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RedirectDelete(string id)
    {
        if (_redirects.Delete(id))
        {
            await NotifyAsync("Deleted", "SEO redirect deleted", "/admin/redirects");
            TempData["Saved"] = "Redirect deleted.";
        }
        return Redirect("/admin/redirects");
    }

    [HttpGet("/admin/media")]
    public IActionResult Media()
    {
        ViewData["Title"] = "Media / Images";
        return View(MediaFiles());
    }

    [HttpPost("/admin/media/upload")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MediaUpload(IFormFile? image, string? imageAlt)
    {
        var (path, error) = await SaveImageAsync(image);
        if (error is null && path is not null && !string.IsNullOrWhiteSpace(imageAlt))
        {
            await UpsertContentAsync("mediaalt",
                System.IO.Path.GetFileName(path), imageAlt.Trim(), DateTime.UtcNow);
            await _db.SaveChangesAsync();
        }
        if (error is null) await NotifyAsync("Added", $"Media image uploaded: {path}", "/admin/media");
        TempData[error is null ? "Saved" : "MediaError"] =
            error ?? $"Image uploaded to the server: {path} — copy this URL wherever it is needed.";
        return RedirectToAction(nameof(Media));
    }

    [HttpPost("/admin/media/alt")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MediaAlt(string? url, string? imageAlt)
    {
        var name = System.IO.Path.GetFileName(url ?? "");
        if (name.Length > 0)
        {
            await UpsertContentAsync("mediaalt", name,
                (imageAlt ?? "").Trim(), DateTime.UtcNow);
            await _db.SaveChangesAsync();
            await NotifyAsync("Updated", $"Media alt text updated: {name}", "/admin/media");
            TempData["Saved"] = $"Alt text saved for {name}.";
        }
        return RedirectToAction(nameof(Media));
    }

    [HttpPost("/admin/media/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MediaDelete(string? url)
    {
        // Only plain filenames inside /uploads or /media may be deleted —
        // never a path, so nothing outside those folders can be touched.
        var name = System.IO.Path.GetFileName(url ?? "");
        var folder = (url ?? "").StartsWith("/media/", StringComparison.Ordinal) ? "media" : "uploads";
        var full = System.IO.Path.Combine(_env.WebRootPath, folder, name);
        if (name.Length > 0 && System.IO.File.Exists(full))
        {
            System.IO.File.Delete(full);
            await NotifyAsync("Deleted", $"Media image deleted: /{folder}/{name}", "/admin/media");
            TempData["Saved"] = $"Deleted /{folder}/{name}. If a page was using this image, upload it again or pick another.";
        }
        else
        {
            TempData["MediaError"] = "That file was not found on the server.";
        }

        return RedirectToAction(nameof(Media));
    }

    // -- Undo / History: every one-level undo snapshot currently stored,
    // with the same restore action the individual screens use.
    [HttpGet("/admin/undo-center")]
    public async Task<IActionResult> UndoCenter()
    {
        ViewData["Title"] = "Undo / History";
        var rows = await _db.ContentSettings
            .Where(setting => setting.Group == AdminUndo.Group)
            .ToListAsync();
        var snapshots = rows
            .Select(row => (Scope: row.Key, Snapshot: UndoSnapshot.FromJson(row.Value)))
            .Where(row => row.Snapshot is not null)
            .OrderByDescending(row => row.Snapshot!.SavedAtUtc)
            .ToList();
        return View(snapshots);
    }

    [HttpGet("/admin/pages/edit/{kind}/{id}")]
    public IActionResult EditPage(string kind, string id, string? lang = null)
    {
        if (string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(id, out var customId)) return NotFound();
            var custom = _db.CmsCustomPages.AsNoTracking().FirstOrDefault(c => c.Id == customId);
            if (custom is null) return NotFound();
            ViewData["Title"] = "Edit CMS Page";
            return View(CustomToForm(custom, lang));
        }
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        ViewData["Title"] = "Edit CMS Page";
        return View(BuildPageForm(page, lang));
    }

    [HttpGet("/admin/pages/create")]
    public IActionResult CreatePage()
    {
        ViewData["Title"] = "Create CMS Page";
        return View("EditPage", new PageEditForm
        {
            Kind = "custom", Id = "0", IsCustom = true, HasFields = true,
            PageType = "Custom Page", IsActive = true, DisplayName = "New Page",
        });
    }

    private PageEditForm CustomToForm(CmsCustomPage c, string? lang = null)
    {
        var ur = string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase);
        string U(string field, string en) => ur ? Cms("/" + c.Slug, "ur." + field) : en;
        return new()
    {
        Kind = "custom", Id = c.Id.ToString(), IsCustom = true, HasFields = true,
        DisplayName = c.PageName, PageName = c.PageName, Url = "/" + c.Slug, Lang = ur ? "ur" : "en",
        PageHeading = U("heading", c.PageHeading), PageType = c.PageType, IsActive = c.IsActive,
        HeroImage = c.PageImage ?? "", HeroAlt = U("hero.alt", c.PageImageAlt ?? ""),
        Title = U("metatitle", c.MetaTitle), MetaKeywords = U("metakeywords", c.MetaKeywords), MetaDescription = U("metadescription", c.MetaDescription),
        PageSchema = c.PageSchema, PublishedAt = c.PublishedAt, ReadMinutes = c.ReadMinutes,
        Body = U("desc1", c.Description1), Description2 = U("desc2", c.Description2), Description3 = U("desc3", c.Description3),
        InfoOne = U("info1", c.InfoOne), InfoTwo = U("info2", c.InfoTwo),
        Faqs = (ur ? _content.PageFaqsUrdu("/" + c.Slug) : _content.PageFaqs("/" + c.Slug)).ToList(),
        FaqUndo = LoadUndo(AdminUndo.FaqScope("/" + c.Slug)),
    };
    }

    private static readonly HashSet<string> ReservedSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "admin", "api", "guides", "tools", "regions", "offices", "resources", "support",
        "faqs", "assistant", "contact-us", "about-us", "privacy-policy", "terms-and-conditions",
        "disclaimer", "find-number", "how-to-check-bill", "online-bill-payment", "complaint-helpline",
        "sitemap.xml", "robots.txt", "uploads", "media", "css", "js", "img", "lib", "calculators", "ur",
    };

    // Peak Hours / Per Unit Tariff (Saad 2026-12-24) are guides, not
    // tools: their chart sections live in the Description 1 editor
    // (cmspage desc1, rendered right after the hero), so the admin
    // Description 1 field reads/writes desc1 for these two pages
    // instead of the tool group Body field.
    private static bool Desc1BoundTool(PageDef page) =>
        page.Url is "/peak-hours-guide" or "/unit-rates-tariff";

    private PageEditForm BuildPageForm(PageDef page, string? lang = null)
    {
        var ur = string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase);
        string U(string field, string en) => ur ? Cms(page.Url, "ur." + field) : en;
        string Written(string key, string fallback)
        {
            var raw = _content.Stored(page.Group, key);
            return string.IsNullOrWhiteSpace(raw)
                   || string.Equals(raw.Trim(), fallback.Trim(), StringComparison.Ordinal)
                ? ""
                : raw;
        }

        var titleFallback = page.HasFields ? PageFallback(page, "title") : "";
        var metaFallback = page.HasFields ? PageFallback(page, "meta") : "";
        var pageNameFallback = page.HasFields ? PageFallback(page, "pagename") : page.DisplayName;
        DateTime? publishDate = DateTime.TryParse(Cms(page.Url, "publishdate"), out var pd) ? pd : null;
        int? readMinutes = int.TryParse(Cms(page.Url, "readminutes"), out var rm) ? rm : null;
        return new PageEditForm
        {
            Kind = page.Kind,
            Id = page.Id,
            Lang = ur ? "ur" : "en",
            DisplayName = page.DisplayName,
            Url = page.Url,
            HasFields = true,
            PageType = PageTypeLabel(page.Kind),
            IsActive = page.Kind == "guide"
                ? _db.BlogPosts.Where(b => b.Slug == page.Id).Select(b => b.IsPublished).FirstOrDefault()
                : _content.CmsIsActive(page.Url),
            PageName = string.IsNullOrWhiteSpace(Cms(page.Url, "name")) ? page.DisplayName : Cms(page.Url, "name"),
            PageHeading = U("heading", page.HasFields ? Written(page.PageNameKey, pageNameFallback) : Cms(page.Url, "heading")),
            Title = U("metatitle", page.HasFields ? Written(page.TitleKey, titleFallback) : Cms(page.Url, "metatitle")),
            MetaDescription = U("metadescription", page.HasFields ? Written(page.MetaKey, metaFallback) : Cms(page.Url, "metadescription")),
            MetaKeywords = U("metakeywords", Cms(page.Url, "metakeywords")),
            PageSchema = Cms(page.Url, "schema"),
            PublishedAt = publishDate,
            ReadMinutes = readMinutes,
            TitleFallback = titleFallback,
            MetaFallback = metaFallback,
            PageNameFallback = pageNameFallback,
            HeroImage = page.HasFields ? _content.Stored(page.Group, page.HeroKey) ?? "" : Cms(page.Url, "hero"),
            HeroAlt = U("hero.alt", page.HasFields ? _content.Stored(page.Group, page.HeroKey + ".alt") ?? "" : Cms(page.Url, "hero.alt")),
            Body = U("desc1", Desc1BoundTool(page) ? Cms(page.Url, "desc1")
                : page.HasFields ? _content.Stored(page.Group, page.BodyKey) ?? "" : Cms(page.Url, "desc1")),
            Description2 = U("desc2", Cms(page.Url, "desc2")),
            Description3 = U("desc3", Cms(page.Url, "desc3")),
            InfoOne = U("info1", Cms(page.Url, "info1")),
            InfoTwo = U("info2", Cms(page.Url, "info2")),
            SectionFields = ur ? new List<SectionFieldForm>() : PageSectionFields(page),
            SectionsTitle = page.Kind == "home" ? "Homepage Sections" : $"{page.DisplayName} Sections",
            Faqs = (ur ? _content.PageFaqsUrdu(page.Url) : _content.PageFaqs(page.Url)).ToList(),
            RegionCardImages = RegionCardImageItems(page),
            HomeSectionImages = HomeSectionImageItems(page),
            Undo = LoadUndo(AdminUndo.PageScope(page.Kind, page.Id)),
            FaqUndo = LoadUndo(AdminUndo.FaqScope(page.Url)),
        };
    }

    /// <summary>Region card images for the Regions hub page only; every
    /// other page gets an empty list, so the section never renders there.
    /// Image is the effective picture (uploaded, else shipped default).</summary>
    private List<RegionCardImageItem> RegionCardImageItems(PageDef page)
    {
        if (!string.Equals(page.Kind, "hub", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(page.Id, "regions", StringComparison.OrdinalIgnoreCase))
        {
            return new List<RegionCardImageItem>();
        }

        return RegionCards.All.Select(card =>
        {
            var stored = _content.Get(RegionCards.Group, card.Key, "");
            var hasCustom = !string.IsNullOrWhiteSpace(stored);
            var alt = _content.Get(RegionCards.Group, card.Key + ".alt", "");
            return new RegionCardImageItem(card.Slug, card.Name, hasCustom ? stored : card.DefaultImage, hasCustom,
                string.IsNullOrWhiteSpace(alt) ? card.Alt : alt);
        }).ToList();
    }

    private static readonly (string Slug, string Name, string Key, string Default, string Alt)[] HomeImages =
    [
        ("how", "How to Check Electricity Bill Online image", "how.image", "/img/how-steps-bill.jpg", "Four steps: find your reference, pick your electricity company, type number and check, view and print your bill"),
        ("tools", "Understand Your Electricity Bill Before You Pay image", "tools.image", "/img/calculator.jpg", "Printed electricity bill with a calculator, pen and glasses on a desk"),
        ("tool1", "Tool card 1 image", "tools.1.image", "/img/tool-bill.webp", "Bill calculator illustration"),
        ("tool2", "Tool card 2 image", "tools.2.image", "/img/tool-clock.webp", "Peak hours illustration"),
        ("tool3", "Tool card 3 image", "tools.3.image", "/img/tool-chart.webp", "Tariff chart illustration"),
        ("charges", "Taxes and Extra Charges image (optional)", "charges.image", "", "Electricity bill taxes and extra charges"),
        ("reference", "Reference Number Help image (optional, replaces sample bill)", "ref.image", "", "Sample bill showing reference number, code and customer ID"),
    ];

    private List<RegionCardImageItem> HomeSectionImageItems(PageDef page)
    {
        if (page.Kind != "home") return new List<RegionCardImageItem>();
        return HomeImages.Select(x =>
        {
            var stored = _content.Stored("sections", x.Key) ?? "";
            var alt = _content.Stored("sections", x.Key + ".alt") ?? "";
            return new RegionCardImageItem(x.Slug, x.Name,
                string.IsNullOrWhiteSpace(stored) ? (x.Default.Length > 0 ? x.Default : "/img/payment.jpg") : stored,
                !string.IsNullOrWhiteSpace(stored),
                string.IsNullOrWhiteSpace(alt) ? x.Alt : alt);
        }).ToList();
    }

    [HttpPost("/admin/pages/home-images/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HomeSectionImagesPost(string kind, string id)
    {
        var page = FindPage(kind, id);
        if (page is null || page.Kind != "home") return NotFound();
        var now = DateTime.UtcNow; var changed = 0; var errors = new List<string>();
        foreach (var x in HomeImages)
        {
            var file = Request.Form.Files.GetFile($"image_{x.Slug}");
            if (file is not null && file.Length > 0)
            {
                var (path, error) = await SaveImageAsync(file);
                if (error is not null) { errors.Add($"{x.Name}: {error}"); continue; }
                if (path is not null) { await UpsertContentAsync("sections", x.Key, path, now); changed++; }
            }
            else if (Request.Form.TryGetValue($"remove_{x.Slug}", out var remove) && remove == "true")
            {
                await UpsertContentAsync("sections", x.Key, "", now); changed++;
            }
            if (Request.Form.TryGetValue($"alt_{x.Slug}", out var alt))
                await UpsertContentAsync("sections", x.Key + ".alt", alt.ToString().Trim(), now);
        }
        await _db.SaveChangesAsync();
        if (errors.Count > 0) TempData["HomeImageError"] = string.Join(" ", errors);
        else TempData["Saved"] = changed == 0 ? "No home section images changed." : $"{changed} home section image(s) saved.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    [HttpPost("/admin/pages/edit/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPagePost(string kind, string id, PageEditForm input, IFormFile? hero, bool removeHero)
    {
        ViewData["Title"] = "Edit CMS Page";
        // Schema must be valid JSON (raw or ld+json script) or empty.
        var schemaRaw = (input.PageSchema ?? "").Trim();
        if (schemaRaw.Length > 0 && ContentSettingsService.CleanSchemaJson(schemaRaw) is null)
        {
            ModelState.AddModelError(nameof(input.PageSchema),
                "Page Schema is not valid JSON. Paste raw JSON or a full ld+json script tag, or leave it empty.");
        }

        if (string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase))
        {
            return await SaveCustomPageAsync(id, input, hero, removeHero);
        }

        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }
        if (string.Equals(input.Lang, "ur", StringComparison.OrdinalIgnoreCase))
        {
            var urNow = DateTime.UtcNow;
            var urGroup = ContentSettingsService.CmsPageGroup;
            string UK(string field) => ContentSettingsService.CmsKey(page.Url, "ur." + field);
            await SnapshotAsync(AdminUndo.PageScope(page.Kind, page.Id), $"{page.DisplayName} Urdu page",
                new[] { "heading","metatitle","metadescription","metakeywords","hero.alt","desc1","desc2","desc3","info1","info2" }
                    .Select(x => (urGroup, UK(x))).ToList());
            await UpsertContentAsync(urGroup, UK("heading"), (input.PageHeading ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("metatitle"), (input.Title ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("metadescription"), (input.MetaDescription ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("metakeywords"), (input.MetaKeywords ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("hero.alt"), (input.HeroAlt ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("desc1"), (input.Body ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("desc2"), (input.Description2 ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("desc3"), (input.Description3 ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("info1"), (input.InfoOne ?? "").Trim(), urNow);
            await UpsertContentAsync(urGroup, UK("info2"), (input.InfoTwo ?? "").Trim(), urNow);
            await _db.SaveChangesAsync();
            TempData["Saved"] = $"{page.DisplayName} Urdu saved.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang = "ur" });
        }

        var now = DateTime.UtcNow;
        string? newHero = null;
        if (hero is not null && hero.Length > 0)
        {
            var (path, error) = await SaveImageAsync(hero);
            if (error is not null) ModelState.AddModelError(string.Empty, error);
            else newHero = path;
        }

        if (!ModelState.IsValid)
        {
            var form = BuildPageForm(page);
            form.PageSchema = input.PageSchema;
            return View("EditPage", form);
        }

        var cmspage = ContentSettingsService.CmsPageGroup;
        string Key(string field) => ContentSettingsService.CmsKey(page.Url, field);
        var snapshotKeys = new List<(string, string)>
        {
            (cmspage, Key("name")), (cmspage, Key("heading")), (cmspage, Key("metatitle")),
            (cmspage, Key("metadescription")), (cmspage, Key("metakeywords")), (cmspage, Key("schema")),
            (cmspage, Key("publishdate")), (cmspage, Key("readminutes")), (cmspage, Key("active")),
            (cmspage, Key("desc1")), (cmspage, Key("desc2")), (cmspage, Key("desc3")),
            (cmspage, Key("info1")), (cmspage, Key("info2")),
            (cmspage, Key("hero")), (cmspage, Key("hero.alt")),
        };
        if (page.HasFields)
        {
            snapshotKeys.AddRange(new[]
            {
                (page.Group, page.TitleKey), (page.Group, page.MetaKey),
                (page.Group, page.PageNameKey), (page.Group, page.BodyKey),
                (page.Group, page.HeroKey), (page.Group, page.HeroKey + ".alt"),
            });
        }
        snapshotKeys.AddRange((input.SectionFields ?? new()).Select(f => (f.Group, f.Key)));
        await SnapshotAsync(AdminUndo.PageScope(page.Kind, page.Id), $"{page.DisplayName} page", snapshotKeys);

        await UpsertContentAsync(cmspage, Key("name"), (input.PageName ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("metakeywords"), (input.MetaKeywords ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("schema"),
            ContentSettingsService.CleanSchemaJson(schemaRaw) ?? "", now);
        await UpsertContentAsync(cmspage, Key("publishdate"),
            input.PublishedAt?.ToString("yyyy-MM-dd") ?? "", now);
        await UpsertContentAsync(cmspage, Key("readminutes"),
            input.ReadMinutes?.ToString() ?? "", now);
        await UpsertContentAsync(cmspage, Key("desc2"), (input.Description2 ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("desc3"), (input.Description3 ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("info1"), (input.InfoOne ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("info2"), (input.InfoTwo ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, Key("active"), input.IsActive ? "true" : "false", now);

        if (page.HasFields)
        {
            await UpsertContentAsync(page.Group, page.TitleKey, (input.Title ?? "").Trim(), now);
            await UpsertContentAsync(page.Group, page.MetaKey, (input.MetaDescription ?? "").Trim(), now);
            await UpsertContentAsync(page.Group, page.PageNameKey, (input.PageHeading ?? "").Trim(), now);
            if (Desc1BoundTool(page))
            {
                // Description 1 editor = cmspage desc1 for these guides;
                // the group Body field is left untouched.
                await UpsertContentAsync(cmspage, Key("desc1"), (input.Body ?? "").Trim(), now);
            }
            else
            {
                await UpsertContentAsync(page.Group, page.BodyKey, (input.Body ?? "").Trim(), now);
            }
            await UpsertContentAsync(page.Group, page.HeroKey + ".alt", (input.HeroAlt ?? "").Trim(), now);
            if (removeHero) { await DeleteContentAsync(page.Group, page.HeroKey); await UpsertContentAsync(cmspage, Key("hero"), "", now); }
            else if (newHero is not null) { await UpsertContentAsync(page.Group, page.HeroKey, newHero, now); await UpsertContentAsync(cmspage, Key("hero"), newHero, now); }
            await UpsertContentAsync(cmspage, Key("hero.alt"), (input.HeroAlt ?? "").Trim(), now);
            // Mirror meta into cmspage so SeoFilter applies it uniformly.
            await UpsertContentAsync(cmspage, Key("metatitle"), (input.Title ?? "").Trim(), now);
            await UpsertContentAsync(cmspage, Key("metadescription"), (input.MetaDescription ?? "").Trim(), now);
        }
        else
        {
            await UpsertContentAsync(cmspage, Key("heading"), (input.PageHeading ?? "").Trim(), now);
            await UpsertContentAsync(cmspage, Key("metatitle"), (input.Title ?? "").Trim(), now);
            await UpsertContentAsync(cmspage, Key("metadescription"), (input.MetaDescription ?? "").Trim(), now);
            await UpsertContentAsync(cmspage, Key("desc1"), (input.Body ?? "").Trim(), now);
            await UpsertContentAsync(cmspage, Key("hero.alt"), (input.HeroAlt ?? "").Trim(), now);
            if (removeHero) await UpsertContentAsync(cmspage, Key("hero"), "", now);
            else if (newHero is not null) await UpsertContentAsync(cmspage, Key("hero"), newHero, now);
        }

        if (page.Kind == "guide")
        {
            var post = await _db.BlogPosts.FirstOrDefaultAsync(b => b.Slug == page.Id);
            if (post is not null) { post.IsPublished = input.IsActive; post.UpdatedAt = now; }
        }

        // This page's own section fields — only coordinates this page owns.
        var allowed = PageSectionFields(page).Select(f => f.Group + "\n" + f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var field in input.SectionFields ?? new())
        {
            if (allowed.Contains(field.Group + "\n" + field.Key))
            {
                await UpsertContentAsync(field.Group, field.Key, (field.Value ?? "").Trim(), now);
            }
        }

        await _db.SaveChangesAsync();
        await NotifyAsync("Updated", $"CMS page updated: {page.DisplayName} ({page.Url})", $"/admin/pages/edit/{page.Kind}/{page.Id}");
        TempData["Saved"] = $"{page.DisplayName} saved.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    private async Task<IActionResult> SaveCustomPageAsync(string id, PageEditForm input, IFormFile? hero, bool removeHero)
    {
        if (string.Equals(input.Lang, "ur", StringComparison.OrdinalIgnoreCase) && id != "0")
        {
            var existing = await _db.CmsCustomPages.AsNoTracking().FirstOrDefaultAsync(c => c.Id == int.Parse(id));
            if (existing is null) return NotFound();
            var urNow = DateTime.UtcNow; var url = "/" + existing.Slug;
            string UK(string field) => ContentSettingsService.CmsKey(url, "ur." + field);
            foreach (var (field, value) in new[] {
                ("heading", input.PageHeading), ("metatitle", input.Title),
                ("metadescription", input.MetaDescription), ("metakeywords", input.MetaKeywords),
                ("hero.alt", input.HeroAlt), ("desc1", input.Body), ("desc2", input.Description2),
                ("desc3", input.Description3), ("info1", input.InfoOne), ("info2", input.InfoTwo) })
                await UpsertContentAsync(ContentSettingsService.CmsPageGroup, UK(field), (value ?? "").Trim(), urNow);
            await _db.SaveChangesAsync();
            TempData["Saved"] = $"{existing.PageName} Urdu saved.";
            return RedirectToAction(nameof(EditPage), new { kind = "custom", id, lang = "ur" });
        }
        var isNew = id == "0";
        var slug = Slugger.Make((input.Url ?? "").Trim().Trim('/'));
        if (string.IsNullOrWhiteSpace(input.PageName)) ModelState.AddModelError(nameof(input.PageName), "Page Name is required.");
        if (slug.Length == 0) ModelState.AddModelError(nameof(input.Url), "URL is required, for example /my-new-page.");
        if (ReservedSlugs.Contains(slug) || PageDefs().Any(pg => pg.Url == "/" + slug))
            ModelState.AddModelError(nameof(input.Url), "That URL already belongs to a built-in page. Choose another URL.");
        var taken = await _db.CmsCustomPages.AnyAsync(c => c.Slug == slug && c.Id.ToString() != id);
        if (taken) ModelState.AddModelError(nameof(input.Url), "That URL already belongs to another CMS page.");

        string? newHero = null;
        if (hero is not null && hero.Length > 0)
        {
            var (path, error) = await SaveImageAsync(hero);
            if (error is not null) ModelState.AddModelError(string.Empty, error);
            else newHero = path;
        }

        if (!ModelState.IsValid)
        {
            input.Kind = "custom"; input.Id = id; input.IsCustom = true; input.HasFields = true;
            input.DisplayName = input.PageName ?? "New Page"; input.PageType = "Custom Page";
            input.Faqs = isNew ? new() : _content.PageFaqs("/" + slug).ToList();
            return View("EditPage", input);
        }

        CmsCustomPage page;
        if (isNew)
        {
            page = new CmsCustomPage { CreatedAt = DateTime.UtcNow };
            _db.CmsCustomPages.Add(page);
        }
        else
        {
            page = await _db.CmsCustomPages.FindAsync(int.Parse(id)) ?? throw new InvalidOperationException();
        }
        var oldUrl = "/" + page.Slug;
        page.PageName = (input.PageName ?? "").Trim();
        page.Slug = slug;
        page.PageHeading = (input.PageHeading ?? "").Trim();
        page.PageType = string.IsNullOrWhiteSpace(input.PageType) ? "Custom Page" : input.PageType.Trim();
        page.IsActive = input.IsActive;
        page.MetaTitle = (input.Title ?? "").Trim();
        page.MetaKeywords = (input.MetaKeywords ?? "").Trim();
        page.MetaDescription = (input.MetaDescription ?? "").Trim();
        page.PageSchema = ContentSettingsService.CleanSchemaJson(input.PageSchema) ?? "";
        page.PublishedAt = input.PublishedAt;
        page.ReadMinutes = input.ReadMinutes;
        page.Description1 = (input.Body ?? "").Trim();
        page.Description2 = (input.Description2 ?? "").Trim();
        page.Description3 = (input.Description3 ?? "").Trim();
        page.InfoOne = (input.InfoOne ?? "").Trim();
        page.InfoTwo = (input.InfoTwo ?? "").Trim();
        page.PageImageAlt = (input.HeroAlt ?? "").Trim();
        if (removeHero) page.PageImage = null;
        else if (newHero is not null) page.PageImage = newHero;
        page.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        // FAQs follow the page if its URL changed.
        if (!isNew && oldUrl != "/" + slug && _content.PageFaqs(oldUrl).Count > 0)
        {
            await UpsertContentAsync(ContentSettingsService.PageFaqsGroup,
                ContentSettingsService.NormalizePageUrl("/" + slug),
                ContentSettingsService.PageFaqsToJson(_content.PageFaqs(oldUrl).ToList()), DateTime.UtcNow);
            await DeleteContentAsync(ContentSettingsService.PageFaqsGroup,
                ContentSettingsService.NormalizePageUrl(oldUrl));
            await _db.SaveChangesAsync();
        }
        await NotifyAsync(isNew ? "Added" : "Updated", $"CMS page {(isNew ? "added" : "updated")}: {page.PageName} (/{page.Slug})", $"/admin/pages/edit/custom/{page.Id}");
        TempData["Saved"] = $"{page.PageName} saved.";
        return RedirectToAction(nameof(EditPage), new { kind = "custom", id = page.Id });
    }

    // Dogzora listing actions: Active/Inactive toggle + Delete (AJAX, SweetAlert).
    [HttpPost("/admin/pages/toggle/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePage(string kind, string id)
    {
        if (string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase))
        {
            var custom = await _db.CmsCustomPages.FindAsync(int.Parse(id));
            if (custom is null) return NotFound();
            custom.IsActive = !custom.IsActive; custom.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await NotifyAsync("Updated", $"CMS page {(custom.IsActive ? "activated" : "deactivated")}: {custom.PageName}", "/admin/pages");
            return Json(new { success = true, active = custom.IsActive, message = $"{custom.PageName} is now {(custom.IsActive ? "Active" : "Inactive")}." });
        }
        var page = FindPage(kind, id);
        if (page is null) return NotFound();
        bool active;
        if (page.Kind == "guide")
        {
            var post = await _db.BlogPosts.FirstOrDefaultAsync(b => b.Slug == page.Id);
            if (post is null) return NotFound();
            post.IsPublished = !post.IsPublished; post.UpdatedAt = DateTime.UtcNow; active = post.IsPublished;
        }
        else
        {
            active = !_content.CmsIsActive(page.Url);
            await UpsertContentAsync(ContentSettingsService.CmsPageGroup,
                ContentSettingsService.CmsKey(page.Url, "active"), active ? "true" : "false", DateTime.UtcNow);
        }
        await _db.SaveChangesAsync();
        await NotifyAsync("Updated", $"Page {(active ? "activated" : "deactivated")}: {page.DisplayName}", "/admin/pages");
        return Json(new { success = true, active, message = $"{page.DisplayName} is now {(active ? "Active" : "Inactive")}." });
    }

    [HttpPost("/admin/pages/delete/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePage(string kind, string id)
    {
        if (string.Equals(kind, "custom", StringComparison.OrdinalIgnoreCase))
        {
            var custom = await _db.CmsCustomPages.FindAsync(int.Parse(id));
            if (custom is null) return NotFound();
            await DeleteContentAsync(ContentSettingsService.PageFaqsGroup,
                ContentSettingsService.NormalizePageUrl("/" + custom.Slug));
            var deletedName = custom.PageName;
            _db.CmsCustomPages.Remove(custom);
            await _db.SaveChangesAsync();
            await NotifyAsync("Deleted", $"CMS page deleted: {deletedName}", "/admin/pages");
            return Json(new { success = true, message = "Page deleted." });
        }
        var page = FindPage(kind, id);
        if (page is null) return NotFound();
        if (page.Kind == "guide")
        {
            var post = await _db.BlogPosts.FirstOrDefaultAsync(b => b.Slug == page.Id);
            if (post is not null) _db.BlogPosts.Remove(post);
            await DeleteContentAsync(ContentSettingsService.PageFaqsGroup,
                ContentSettingsService.NormalizePageUrl(page.Url));
            await _db.SaveChangesAsync();
            await NotifyAsync("Deleted", $"Guide deleted: {page.DisplayName}", "/admin/guides");
            return Json(new { success = true, message = "Guide deleted." });
        }
        // Built-in page: the route is code, so Delete clears every CMS
        // override + FAQs for it — the page returns to shipped content.
        var prefix = ContentSettingsService.NormalizePageUrl(page.Url) + ".";
        var rows = await _db.ContentSettings
            .Where(setting => (setting.Group == ContentSettingsService.CmsPageGroup && setting.Key.StartsWith(prefix))
                              || (setting.Group == ContentSettingsService.PageFaqsGroup
                                  && setting.Key == ContentSettingsService.NormalizePageUrl(page.Url)))
            .ToListAsync();
        _db.ContentSettings.RemoveRange(rows);
        if (page.HasFields)
        {
            foreach (var key in new[] { page.TitleKey, page.MetaKey, page.PageNameKey, page.BodyKey, page.HeroKey, page.HeroKey + ".alt" })
                await DeleteContentAsync(page.Group, key);
        }
        await _db.SaveChangesAsync();
        await NotifyAsync("Deleted", $"CMS content cleared: {page.DisplayName}", "/admin/pages");
        return Json(new { success = true, message = $"{page.DisplayName}: CMS content cleared — built-in page restored to shipped content." });
    }

    // -- Per-page FAQs (Saad 2026-12-11): the FAQs section at the bottom of
    // every Admin → Pages form. One row per page in ContentSettings
    // ("pagefaqs", key = page URL, value = JSON array of { Question, Answer }).
    // Bulk paste: blocks separated by blank lines; odd blocks are questions,
    // even blocks are answers (a multi-line answer stays one block).
    [HttpPost("/admin/pages/faq/add/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqAdd(string kind, string id, string? question, string? answer, string? lang = null)
    {
        var page = FindPageOrCustom(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = (string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase) ? _content.PageFaqsUrdu(page.Url) : _content.PageFaqs(page.Url)).ToList();
        question = (question ?? "").Trim();
        answer = (answer ?? "").Trim();
        if (question.Length == 0 || answer.Length == 0)
        {
            TempData["FaqError"] = "Add both a question and an answer.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
        }

        faqs.Add(new FaqItem(question, answer));
        await SavePageFaqsAsync(page, faqs, lang);
        await NotifyAsync("Added", "FAQ added", "/admin/pages");
            TempData["Saved"] = "FAQ added.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
    }

    [HttpPost("/admin/pages/faq/bulk/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqBulk(string kind, string id, string? bulkText, string? lang = null)
    {
        var page = FindPageOrCustom(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var (parsed, skipped) = ContentSettingsService.ParseBulkFaqs(bulkText);
        if (parsed.Count == 0)
        {
            TempData["FaqError"] = "Nothing to add — paste a question, a blank line, then its answer, then a blank line, then the next question.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
        }

        var faqs = (string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase) ? _content.PageFaqsUrdu(page.Url) : _content.PageFaqs(page.Url)).ToList();
        faqs.AddRange(parsed);
        await SavePageFaqsAsync(page, faqs, lang);
        await NotifyAsync("Added", $"{parsed.Count} FAQ(s) added (bulk)", "/admin/pages");
        TempData["Saved"] = skipped == 0
            ? $"{parsed.Count} FAQ(s) added."
            : $"{parsed.Count} FAQ(s) added; {skipped} block(s) skipped (a question with no answer).";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
    }

    [HttpPost("/admin/pages/faq/edit/{kind}/{id}/{index:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqEdit(string kind, string id, int index, string? question, string? answer, string? lang = null)
    {
        var page = FindPageOrCustom(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = (string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase) ? _content.PageFaqsUrdu(page.Url) : _content.PageFaqs(page.Url)).ToList();
        if (index < 0 || index >= faqs.Count)
        {
            return NotFound();
        }

        question = (question ?? "").Trim();
        answer = (answer ?? "").Trim();
        if (question.Length == 0 || answer.Length == 0)
        {
            TempData["FaqError"] = "A FAQ needs both a question and an answer.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
        }

        faqs[index] = new FaqItem(question, answer);
        await SavePageFaqsAsync(page, faqs, lang);
        await NotifyAsync("Updated", "FAQ updated", "/admin/pages");
            TempData["Saved"] = "FAQ updated.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
    }

    [HttpPost("/admin/pages/faq/delete/{kind}/{id}/{index:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqDelete(string kind, string id, int index, string? lang = null)
    {
        var page = FindPageOrCustom(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = (string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase) ? _content.PageFaqsUrdu(page.Url) : _content.PageFaqs(page.Url)).ToList();
        if (index < 0 || index >= faqs.Count)
        {
            return NotFound();
        }

        faqs.RemoveAt(index);
        await SavePageFaqsAsync(page, faqs, lang);
        await NotifyAsync("Deleted", "FAQ deleted", "/admin/pages");
            TempData["Saved"] = "FAQ deleted.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id, lang });
    }

    [HttpPost("/admin/pages/faq/image/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqImage(string kind, string id, IFormFile? faqImage,
        string? faqImageAlt, bool removeFaqImage, string? returnUrl)
    {
        var page = FindPageOrCustom(kind, id);
        if (page is null) return NotFound();
        var back = !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith("/admin/", StringComparison.Ordinal)
            ? returnUrl : $"/admin/pages/edit/{page.Kind}/{page.Id}";
        string? newImage = null;
        if (faqImage is not null && faqImage.Length > 0)
        {
            var (path, error) = await SaveImageAsync(faqImage);
            if (error is not null) { TempData["FaqImageError"] = error; return Redirect(back); }
            newImage = path;
        }
        var cmspage = ContentSettingsService.CmsPageGroup;
        await SnapshotAsync(AdminUndo.FaqScope(page.Url), $"{page.DisplayName} FAQ image",
            new[] { (cmspage, ContentSettingsService.CmsKey(page.Url, "faqimage")),
                    (cmspage, ContentSettingsService.CmsKey(page.Url, "faqimage.alt")) });
        var now = DateTime.UtcNow;
        if (removeFaqImage)
            await UpsertContentAsync(cmspage, ContentSettingsService.CmsKey(page.Url, "faqimage"), "", now);
        else if (newImage is not null)
            await UpsertContentAsync(cmspage, ContentSettingsService.CmsKey(page.Url, "faqimage"), newImage, now);
        await UpsertContentAsync(cmspage, ContentSettingsService.CmsKey(page.Url, "faqimage.alt"),
            (faqImageAlt ?? "").Trim(), now);
        await _db.SaveChangesAsync();
        TempData["Saved"] = "FAQ section image saved.";
        return Redirect(back);
    }

    /// <summary>Writes a page's FAQ list. An empty list deletes the row, so the page falls back to its shipped FAQs (or none).</summary>
    private async Task SavePageFaqsAsync(PageDef page, IReadOnlyList<FaqItem> faqs, string? lang = null)
    {
        var key = ContentSettingsService.NormalizePageUrl(page.Url) + (string.Equals(lang, "ur", StringComparison.OrdinalIgnoreCase) ? ".ur" : "");
        await SnapshotAsync(
            AdminUndo.FaqScope(page.Url),
            $"{page.DisplayName} FAQs",
            new[] { (ContentSettingsService.PageFaqsGroup, key) });
        if (faqs.Count == 0)
        {
            await DeleteContentAsync(ContentSettingsService.PageFaqsGroup, key);
        }
        else
        {
            await UpsertContentAsync(ContentSettingsService.PageFaqsGroup, key, ContentSettingsService.PageFaqsToJson(faqs), DateTime.UtcNow);
        }

        await _db.SaveChangesAsync();
    }

    // -- Region card images (Saad 2026-12-12): the /regions cards show an
    // illustration each; Admin replaces any of them from the Regions hub
    // page form (Admin → Pages → Regions) without a deploy. Stored as
    // ContentSettings ("regioncards", "{slug}.image"); an empty value
    // brings back the shipped illustration in /img/regions/.
    [HttpPost("/admin/pages/region-images/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegionCardImagesPost(string kind, string id)
    {
        var page = FindPage(kind, id);
        if (page is null
            || !string.Equals(page.Kind, "hub", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(page.Id, "regions", StringComparison.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        var now = DateTime.UtcNow;
        var changed = 0;
        var errors = new List<string>();
        foreach (var card in RegionCards.All)
        {
            var file = Request.Form.Files.GetFile($"image_{card.Slug}");
            if (file is not null && file.Length > 0)
            {
                var (path, error) = await SaveImageAsync(file);
                if (error is not null)
                {
                    // Invalid file: report it and leave this card unchanged.
                    errors.Add($"{card.Name}: {error}");
                    continue;
                }

                if (path is not null)
                {
                    await UpsertContentAsync(RegionCards.Group, card.Key, path, now);
                    changed++;
                }
            }
            else if (Request.Form.TryGetValue($"remove_{card.Slug}", out var remove) && remove == "true")
            {
                await UpsertContentAsync(RegionCards.Group, card.Key, "", now);
                changed++;
            }
            if (Request.Form.TryGetValue($"alt_{card.Slug}", out var altValue))
            {
                await UpsertContentAsync(RegionCards.Group, card.Key + ".alt",
                    altValue.ToString().Trim(), now);
            }
        }

        await _db.SaveChangesAsync();
        if (errors.Count > 0)
        {
            TempData["RegionImageError"] = string.Join(" ", errors)
                + (changed > 0 ? $" {changed} other region image(s) saved." : "");
        }
        else
        {
            if (changed > 0) await NotifyAsync("Updated", $"Region card images updated ({changed})", "/admin/pages");
            TempData["Saved"] = changed == 0 ? "No region card images changed." : $"{changed} region card image(s) saved.";
        }

        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }


    // -- Tool card images (Saad 2026-12-09): the /tools cards show an
    // illustration each; Admin can replace any of them here without a
    // deploy. Stored as ContentSettings ("providers",
    // nav.tool.<slug>.image); deleting the row restores the shipped art.
    [HttpGet("/admin/tools")]
    public IActionResult Tools()
    {
        ViewData["Title"] = "Tools Management";
        return View(ToolImageItems());
    }

    [HttpPost("/admin/tools")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToolsPost()
    {
        ViewData["Title"] = "Tools Management";
        var now = DateTime.UtcNow;
        var changed = 0;
        foreach (var item in ToolImageItems())
        {
            var file = Request.Form.Files.GetFile($"image_{item.Slug}");
            if (file is not null && file.Length > 0)
            {
                var (path, error) = await SaveImageAsync(file);
                if (error is not null)
                {
                    ModelState.AddModelError("", $"{item.Title}: {error}");
                    continue;
                }

                if (path is not null)
                {
                    await UpsertContentAsync("providers", item.Slug.StartsWith("guide-") ? $"nav.guide-card.{item.Slug[6..]}.image" : $"nav.tool.{item.Slug}.image", path, now);
                    changed++;
                }
            }
            else if (Request.Form.TryGetValue($"remove_{item.Slug}", out var remove) && remove == "true")
            {
                await DeleteContentAsync("providers", item.Slug.StartsWith("guide-") ? $"nav.guide-card.{item.Slug[6..]}.image" : $"nav.tool.{item.Slug}.image");
                changed++;
            }

            // Alt text (issue 7): saved whether or not a new image came with it.
            if (Request.Form.TryGetValue($"alt_{item.Slug}", out var alt))
            {
                var altText = alt.ToString().Trim();
                if (!string.Equals(altText, item.AltText, StringComparison.Ordinal))
                {
                    await UpsertContentAsync("providers", item.Slug.StartsWith("guide-") ? $"nav.guide-card.{item.Slug[6..]}.image.alt" : $"nav.tool.{item.Slug}.image.alt", altText, now);
                    changed++;
                }
            }
        }

        if (!ModelState.IsValid)
        {
            return View("Tools", ToolImageItems());
        }

        await _db.SaveChangesAsync();
        if (changed > 0) await NotifyAsync("Updated", $"Tool card images updated ({changed})", "/admin/tools");
        TempData["Saved"] = changed == 0 ? "No tool images changed." : $"{changed} tool image(s) saved.";
        return RedirectToAction(nameof(Tools));
    }

    private List<ToolImageItem> ToolImageItems()
    {
        var items = new List<ToolImageItem>
        {
            new("bill-checker", "Electricity Bill Checker", "/",
                _content.NavImage(new NavLink("Electricity Bill Checker", "/")),
                _content.Stored("providers", "nav.tool.bill-checker.image.alt") ?? ""),
        };
        items.AddRange(SiteNav.ToolLinks.Select(link =>
        {
            var slug = ContentSettingsService.ToolSlugFor(link) ?? "";
            return new ToolImageItem(slug, link.Title, link.Href, _content.NavImage(link),
                _content.Stored("providers", $"nav.tool.{slug}.image.alt") ?? "");
        }));
        // Every published guide (not just the 5 hub guides): its card +
        // hero image is replaceable here (Saad 2026-12-24). The guide's
        // own cover upload (Admin -> Guides -> Edit) still wins on cards.
        var guides = _db.BlogPosts.AsNoTracking()
            .Where(post => post.IsPublished)
            .OrderByDescending(post => post.PublishedAt)
            .Select(post => new { post.Slug, post.Title, post.Heading })
            .ToList();
        if (guides.Count == 0)
        {
            items.AddRange(ContentSettingsService.HubGuides.Select(g => new ToolImageItem(
                $"guide-{g.Slug}", $"Guide: {g.Title}", g.Href, _content.GuideImage(g.Slug),
                _content.Stored("providers", $"nav.guide-card.{g.Slug}.image.alt") ?? "")));
        }
        else
        {
            items.AddRange(guides.Select(g => new ToolImageItem(
                $"guide-{g.Slug}",
                $"Guide: {(string.IsNullOrWhiteSpace(g.Heading) ? g.Title : g.Heading)}",
                $"/guides/{g.Slug}", _content.GuideImage(g.Slug),
                _content.Stored("providers", $"nav.guide-card.{g.Slug}.image.alt") ?? "")));
        }
        return items;
    }

    // -- Undo last save (issue 9) -------------------------------------------
    // Before a Pages / Site content / FAQ save, the previous values are
    // snapshotted into ContentSettings ("adminundo", key = scope). Undo
    // restores them (a null value deletes the row again) and clears the
    // snapshot: one level, exactly the last save in that scope.

    private UndoSnapshot? LoadUndo(string scope) =>
        UndoSnapshot.FromJson(_content.Stored(AdminUndo.Group, scope));

    private async Task SnapshotAsync(string scope, string label, IEnumerable<(string Group, string Key)> keys)
    {
        var entries = new List<UndoEntry>();
        foreach (var (group, key) in keys)
        {
            var row = await _db.ContentSettings.AsNoTracking()
                .FirstOrDefaultAsync(setting => setting.Group == group && setting.Key == key);
            entries.Add(new UndoEntry(group, key, row?.Value));
        }

        var snapshot = new UndoSnapshot(label, DateTime.UtcNow, entries);
        await UpsertContentAsync(AdminUndo.Group, scope, snapshot.ToJson(), DateTime.UtcNow);
        await _db.SaveChangesAsync();
    }

    [HttpPost("/admin/undo")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Undo(string scope, string? returnUrl)
    {
        var snapshot = string.IsNullOrWhiteSpace(scope) ? null : LoadUndo(scope);
        if (snapshot is null)
        {
            TempData["Saved"] = "There is no previous save to undo.";
        }
        else
        {
            var now = DateTime.UtcNow;
            foreach (var entry in snapshot.Entries)
            {
                if (entry.Value is null)
                {
                    await DeleteContentAsync(entry.Group, entry.Key);
                }
                else
                {
                    await UpsertContentAsync(entry.Group, entry.Key, entry.Value, now);
                }
            }

            await DeleteContentAsync(AdminUndo.Group, scope);
            await _db.SaveChangesAsync();
            await NotifyAsync("Updated", $"Undo applied: {snapshot.Label}", "/admin/undo-center");
            TempData["Saved"] = $"Undo done — the previous values for {snapshot.Label} are back.";
        }

        return !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));
    }

    // -- Rich text editor image upload (issue 0) -----------------------------
    // TinyMCE posts the file here; same validation as every other admin
    // image upload (JPG/PNG/WebP, under 2 MB, saved under /uploads/). The
    // alt text is typed in the editor's image dialog and stored in the
    // article HTML itself.
    [HttpPost("/admin/editor-image")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditorImage(IFormFile? file)
    {
        var (path, error) = await SaveImageAsync(file);
        if (error is not null || path is null)
        {
            return BadRequest(new { error = new { message = error ?? "Image upload failed." } });
        }

        return Json(new { location = path });
    }

    private async Task UpsertContentAsync(string group, string key, string value, DateTime now)
    {
        var row = await _db.ContentSettings.FirstOrDefaultAsync(setting => setting.Group == group && setting.Key == key);
        if (row is null)
        {
            _db.ContentSettings.Add(new ContentSetting
            {
                Group = group,
                Key = key,
                Value = value,
                UpdatedAt = now,
            });
        }
        else
        {
            row.Value = value;
            row.UpdatedAt = now;
        }
    }

    private async Task DeleteContentAsync(string group, string key)
    {
        var row = await _db.ContentSettings.FirstOrDefaultAsync(setting => setting.Group == group && setting.Key == key);
        if (row is not null)
        {
            _db.ContentSettings.Remove(row);
        }
    }

    [HttpGet("/admin/login")]
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl, string? frozen)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "Admin login";
        ViewData["ReturnUrl"] = returnUrl;
        if (frozen == "1") ViewData["Error"] = "Your account has been frozen by the main admin. Please contact the main admin.";
        return View();
    }

    [HttpPost("/admin/login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl, bool rememberMe)
    {
        // Validate antiforgery manually: a stale form (opened before a deploy,
        // or on the old domain) must land back on the login page with a clear
        // message and a fresh token, not a bare 400 / branded 404 page.
        try
        {
            var antiforgery = HttpContext.RequestServices
                .GetRequiredService<Microsoft.AspNetCore.Antiforgery.IAntiforgery>();
            await antiforgery.ValidateRequestAsync(HttpContext);
        }
        catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
        {
            ViewData["Title"] = "Admin login";
            ViewData["Error"] = "Your session expired. Please enter your details again.";
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }
        var login = (username ?? "").Trim();
        var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        var expectedPassword = _config["Admin:Password"] ?? "";

        // Main admin: existing config account, full access, never frozen.
        if (_users.IsMainAdminLogin(login) && expectedPassword.Length > 0
            && string.Equals(password, expectedPassword, StringComparison.Ordinal))
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, _users.MainAdminName),
                new(ClaimTypes.Email, login),
                new(ClaimTypes.Role, "Main Admin"),
                new("isMainAdmin", "true"),
                new("uid", AdminUsers.MainAdminId),
            };
            await SignInClaimsAsync(claims, rememberMe);
            _users.LogLogin(_users.MainAdminName, login, "Signed in", ip);
            return AfterLogin(returnUrl);
        }

        // Sub-admin profile: email + hashed password, section access applies.
        var profile = _users.FindByEmail(login);
        if (profile != null && AdminUsers.VerifyPassword(password ?? "", profile.PasswordHash))
        {
            if (profile.IsFrozen)
            {
                _users.LogLogin(profile.Name, profile.Email, "Blocked (frozen)", ip);
                ViewData["Title"] = "Admin login";
                ViewData["Error"] = "Your account has been frozen by the main admin. Please contact the main admin.";
                ViewData["ReturnUrl"] = returnUrl;
                return View();
            }
            var claims = new List<Claim>
            {
                new(ClaimTypes.Name, profile.Name),
                new(ClaimTypes.Email, profile.Email),
                new(ClaimTypes.Role, profile.Role),
                new("uid", profile.Id),
            };
            claims.AddRange(profile.Sections.Select(section => new Claim("section", section)));
            await SignInClaimsAsync(claims, rememberMe);
            _users.RecordLogin(profile.Email);
            _users.LogLogin(profile.Name, profile.Email, "Signed in", ip);
            return AfterLogin(returnUrl);
        }

        _users.LogLogin(profile?.Name ?? login, login, "Failed", ip);
        ViewData["Title"] = "Admin login";
        ViewData["Error"] = "Those details do not match.";
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    private async Task SignInClaimsAsync(List<Claim> claims, bool rememberMe)
    {
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = rememberMe });
    }

    private IActionResult AfterLogin(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction(nameof(Index));

    [HttpPost("/admin/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        _users.LogLogin(AdminUsers.DisplayName(User),
            User.FindFirstValue(ClaimTypes.Email) ?? "", "Signed out",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "");
        await HttpContext.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("/admin/access-denied")]
    public IActionResult AccessDenied()
    {
        ViewData["Title"] = "Access Denied";
        return View();
    }

    [HttpGet("/admin/avatar/{id}")]
    public IActionResult Avatar(string id)
    {
        var file = _users.AvatarFile(id);
        if (file == null) return NotFound();
        var type = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
        return PhysicalFile(file, type);
    }

    // ---- My Profile (every signed-in admin) ----
    [HttpGet("/admin/profile")]
    public IActionResult Profile()
    {
        ViewData["Title"] = "My Profile";
        ViewBag.IsMain = AdminUsers.IsMainAdmin(User);
        ViewBag.Name = AdminUsers.DisplayName(User);
        ViewBag.Email = User.FindFirstValue(ClaimTypes.Email) ?? "";
        ViewBag.Role = AdminUsers.RoleOf(User);
        ViewBag.AvatarUrl = _users.CurrentAvatarUrl(User);
        var profile = _users.FindByEmail((string)ViewBag.Email);
        ViewBag.Sections = AdminUsers.IsMainAdmin(User)
            ? AdminUsers.AllSections.Select(s => s.Label).ToList()
            : (profile?.Sections ?? new List<string>())
                .Select(k => AdminUsers.AllSections.FirstOrDefault(s => s.Key == k)?.Label ?? k).ToList();
        ViewBag.LastLogin = profile?.LastLoginAt;
        return View();
    }

    [HttpPost("/admin/profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProfileSave(string name, IFormFile? image, bool removeImage,
        string? currentPassword, string? newPassword)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) { TempData["Error"] = "Name cannot be empty."; return Redirect("/admin/profile"); }
        var isMain = AdminUsers.IsMainAdmin(User);
        var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
        var id = isMain ? AdminUsers.MainAdminId : User.FindFirstValue("uid") ?? "";

        if (removeImage) _users.RemoveAvatar(id);
        var (imgOk, imgError) = _users.SaveAvatar(id, image);
        if (!imgOk) { TempData["Error"] = imgError; return Redirect("/admin/profile"); }

        if (isMain) _users.SetMainAdminName(name);
        else _users.UpdateOwnName(email, name);

        if (!string.IsNullOrEmpty(newPassword))
        {
            if (isMain)
            {
                TempData["Error"] = "The main admin password is set in server configuration and cannot be changed here.";
                return Redirect("/admin/profile");
            }
            if (newPassword.Length < 8) { TempData["Error"] = "New password must be at least 8 characters."; return Redirect("/admin/profile"); }
            if (!_users.ChangeOwnPassword(email, currentPassword ?? "", newPassword))
            {
                TempData["Error"] = "Current password is incorrect.";
                return Redirect("/admin/profile");
            }
        }

        // Refresh the name claim so welcome/sidebar update immediately.
        var identity = (ClaimsIdentity)User.Identity!;
        var nameClaim = identity.FindFirst(ClaimTypes.Name);
        if (nameClaim != null) identity.RemoveClaim(nameClaim);
        identity.AddClaim(new Claim(ClaimTypes.Name, name));
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        TempData["Saved"] = "Profile updated.";
        return Redirect("/admin/profile");
    }

    // ---- Admin Users (main admin only; enforced by AdminAccessFilter) ----
    [HttpGet("/admin/users")]
    public IActionResult Users()
    {
        ViewData["Title"] = "Admin Users";
        ViewBag.Users = _users.GetAll();
        ViewBag.MainName = _users.MainAdminName;
        ViewBag.MainUsername = _users.MainAdminUsername;
        ViewBag.MainAvatar = _users.AvatarUrl(AdminUsers.MainAdminId);
        ViewBag.LoginHistory = _users.LoginHistory(15);
        return View();
    }

    [HttpGet("/admin/users/create")]
    public IActionResult UserCreate()
    {
        ViewData["Title"] = "Create Admin Profile";
        ViewBag.User = null;
        return View("UserForm");
    }

    [HttpGet("/admin/users/edit/{id}")]
    public IActionResult UserEdit(string id)
    {
        var user = _users.FindById(id);
        if (user == null) return NotFound();
        ViewData["Title"] = "Edit Admin Profile";
        ViewBag.User = user;
        return View("UserForm");
    }

    [HttpPost("/admin/users/save")]
    [ValidateAntiForgeryToken]
    public IActionResult UserSave(string? id, string name, string email, string? password,
        string role, List<string>? sections, IFormFile? image, bool removeImage)
    {
        name = (name ?? "").Trim();
        email = (email ?? "").Trim();
        role = AdminUsers.Roles.Contains(role) ? role : "Custom";
        sections ??= new List<string>();
        if (name.Length == 0 || !email.Contains('@'))
        {
            TempData["Error"] = "Please enter a name and a valid email.";
            return Redirect(string.IsNullOrEmpty(id) ? "/admin/users/create" : $"/admin/users/edit/{id}");
        }

        string userId;
        if (string.IsNullOrEmpty(id))
        {
            if (string.IsNullOrEmpty(password) || password.Length < 8)
            {
                TempData["Error"] = "Password must be at least 8 characters.";
                return Redirect("/admin/users/create");
            }
            var (ok, error, newId) = _users.Create(name, email, password, role, sections,
                AdminUsers.DisplayName(User));
            if (!ok) { TempData["Error"] = error; return Redirect("/admin/users/create"); }
            userId = newId;
            TempData["Saved"] = $"Profile created for {name}.";
        }
        else
        {
            var (ok, error) = _users.Update(id, name, email, role, sections);
            if (!ok) { TempData["Error"] = error; return Redirect($"/admin/users/edit/{id}"); }
            userId = id;
            TempData["Saved"] = $"Profile updated for {name}.";
        }

        if (removeImage) _users.RemoveAvatar(userId);
        var (imgOk, imgError) = _users.SaveAvatar(userId, image);
        if (!imgOk) TempData["Error"] = imgError;
        return Redirect("/admin/users");
    }

    [HttpPost("/admin/users/freeze/{id}")]
    [ValidateAntiForgeryToken]
    public IActionResult UserFreeze(string id)
    {
        var user = _users.FindById(id);
        if (user != null && _users.SetFrozen(id, true))
            TempData["Saved"] = $"{user.Name} has been frozen and signed out.";
        return Redirect("/admin/users");
    }

    [HttpPost("/admin/users/unfreeze/{id}")]
    [ValidateAntiForgeryToken]
    public IActionResult UserUnfreeze(string id)
    {
        var user = _users.FindById(id);
        if (user != null && _users.SetFrozen(id, false))
            TempData["Saved"] = $"{user.Name} can sign in again.";
        return Redirect("/admin/users");
    }

    [HttpPost("/admin/users/delete/{id}")]
    [ValidateAntiForgeryToken]
    public IActionResult UserDelete(string id)
    {
        var user = _users.FindById(id);
        if (user != null && _users.Delete(id))
            TempData["Saved"] = $"Profile deleted for {user.Name}.";
        return Redirect("/admin/users");
    }

    [HttpPost("/admin/users/reset-password/{id}")]
    [ValidateAntiForgeryToken]
    public IActionResult UserResetPassword(string id, string newPassword)
    {
        var user = _users.FindById(id);
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
        {
            TempData["Error"] = "New password must be at least 8 characters.";
            return Redirect("/admin/users");
        }
        if (user != null && _users.ResetPassword(id, newPassword))
            TempData["Saved"] = $"Password reset for {user.Name}.";
        return Redirect("/admin/users");
    }

    // ---- Activity Tracking ----
    [HttpGet("/admin/activity")]
    public IActionResult Activity(string? user, string? action, string? q, string? from, string? to)
    {
        ViewData["Title"] = "Activity Tracking";
        var rows = _users.Activity(1000).AsEnumerable();
        if (!string.IsNullOrWhiteSpace(user))
            rows = rows.Where(r => r.Email.Equals(user, StringComparison.OrdinalIgnoreCase)
                                   || r.Name.Equals(user, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(action))
            rows = rows.Where(r => r.Action.Equals(action, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(q))
            rows = rows.Where(r => (r.Detail + " " + r.Section + " " + r.Name)
                .Contains(q, StringComparison.OrdinalIgnoreCase));
        if (DateTime.TryParse(from, out var fromDate))
            rows = rows.Where(r => DateTime.TryParse(r.At, out var at) && at.Date >= fromDate.Date);
        if (DateTime.TryParse(to, out var toDate))
            rows = rows.Where(r => DateTime.TryParse(r.At, out var at) && at.Date <= toDate.Date);
        ViewBag.Rows = rows.Take(300).ToList();
        ViewBag.AllUsers = _users.Activity(1000)
            .Select(r => (r.Name, r.Email)).Distinct().ToList();
        ViewBag.LoginHistory = _users.LoginHistory(50);
        ViewBag.FilterUser = user; ViewBag.FilterAction = action;
        ViewBag.FilterQ = q; ViewBag.FilterFrom = from; ViewBag.FilterTo = to;
        return View();
    }

    [HttpGet("/admin/guides")]
    public async Task<IActionResult> Guides()
    {
        ViewData["Title"] = "Guides / Blog";
        ViewBag.FaqCounts = _db.BlogPosts.AsNoTracking().ToList().ToDictionary(b => b.Slug, b => _content.PageFaqs("/guides/" + b.Slug).Count);
        var posts = await _db.BlogPosts.OrderByDescending(post => post.UpdatedAt).ToListAsync();
        return View(posts);
    }

    [HttpGet("/admin/guides/edit/{id:int?}")]
    public async Task<IActionResult> EditGuide(int? id)
    {
        ViewData["Title"] = id is null ? "New guide" : "Edit guide";
        if (id is null)
        {
            ViewBag.ImageAlt = "";
            ViewBag.OriginalSlug = "";
            ViewBag.Description2 = ""; ViewBag.Description3 = ""; ViewBag.InfoOne = ""; ViewBag.InfoTwo = "";
            ViewBag.PageSchema = ""; ViewBag.ReadMinutes = "";
            ViewBag.Faqs = new List<FaqItem>(); ViewBag.FaqUndo = null;
            return View(new BlogPost { IsPublished = true });
        }

        // AsNoTracking: the body conversion below is for the editor only and
        // must never persist until the team actually saves.
        var post = await _db.BlogPosts.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (post is null)
        {
            return NotFound();
        }

        // Rich text editor (issue 0): an old plain-text guide is converted
        // to the same HTML visitors see today, so the team edits formatted
        // text — never ## signs. Saving stores HTML; the front end renders
        // both formats (GuideBody).
        post.Body = GuideBody.ToEditorHtml(post.Body);
        ViewBag.ImageAlt = _content.Stored("guidealt", post.Slug) ?? "";
        ViewBag.OriginalSlug = post.Slug;
        var guideUrl = "/guides/" + post.Slug;
        ViewBag.Description2 = Cms(guideUrl, "desc2");
        ViewBag.Description3 = Cms(guideUrl, "desc3");
        ViewBag.InfoOne = Cms(guideUrl, "info1");
        ViewBag.InfoTwo = Cms(guideUrl, "info2");
        ViewBag.PageSchema = Cms(guideUrl, "schema");
        ViewBag.ReadMinutes = Cms(guideUrl, "readminutes");
        ViewBag.Faqs = _content.PageFaqs(guideUrl).ToList();
        ViewBag.FaqUndo = LoadUndo(AdminUndo.FaqScope(guideUrl));
        return View(post);
    }

    [HttpPost("/admin/guides/edit/{id:int?}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditGuide(int? id, BlogPost input, IFormFile? cover, bool removeImage,
        string? imageAlt, bool slugAck, string? description2, string? description3,
        string? infoOne, string? infoTwo, string? pageSchema, string? readMinutes)
    {
        // Empty form values bind as null; coalesce before trimming so
        // clearing a field can never crash the save.
        input.Title = (input.Title ?? "").Trim();
        input.Heading = input.Heading?.Trim();
        input.Excerpt = (input.Excerpt ?? "").Trim();
        input.Body = (input.Body ?? "").Trim();
        input.MetaDescription = (input.MetaDescription ?? "").Trim();
        input.MetaKeywords = (input.MetaKeywords ?? "").Trim();
        input.Slug = Slugger.Make(string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug);
        // Non-nullable string properties get an implicit "required" error
        // when the team clears them; these fields may legitimately be
        // empty, and Title/Body are checked manually below.
        foreach (var optional in new[]
                 {
                     nameof(input.Title), nameof(input.Slug), nameof(input.Excerpt),
                     nameof(input.Body), nameof(input.MetaDescription), nameof(input.MetaKeywords),
                 })
        {
            ModelState.Remove(optional);
        }

        if (input.Title.Length == 0 || input.Body.Length == 0 || input.Slug.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Title and article are both required — do not leave them empty.");
        }

        var slugTaken = await _db.BlogPosts.AnyAsync(post => post.Slug == input.Slug && post.Id != input.Id);
        if (slugTaken)
        {
            ModelState.AddModelError(nameof(input.Slug), "This address already belongs to another guide — write a different address.");
        }

        // Issue 6: changing an existing guide's address breaks Google
        // ranking and old links, so it needs an explicit tick first.
        BlogPost? existing = input.Id == 0 ? null : await _db.BlogPosts.FindAsync(input.Id);
        var oldSlug = existing?.Slug;
        var slugChanged = existing is not null
            && !string.Equals(oldSlug, input.Slug, StringComparison.Ordinal);
        if (slugChanged && !slugAck)
        {
            ModelState.AddModelError(nameof(input.Slug),
                "The address (URL) is changing — first tick the warning box below, or it will not save. Changing the URL can break the Google ranking and old links.");
        }

        var schemaRaw = (pageSchema ?? "").Trim();
        if (schemaRaw.Length > 0 && ContentSettingsService.CleanSchemaJson(schemaRaw) is null)
        {
            ModelState.AddModelError("pageSchema",
                "Page Schema is not valid JSON. Paste raw JSON or a full ld+json script tag, or leave it empty.");
        }

        var imageError = await SaveImageAsync(cover);
        if (imageError.Error is not null)
        {
            ModelState.AddModelError(string.Empty, imageError.Error);
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = input.Id == 0 ? "New guide" : "Edit guide";
            ViewBag.ImageAlt = imageAlt ?? "";
            ViewBag.OriginalSlug = existing?.Slug ?? "";
            ViewBag.Description2 = description2 ?? ""; ViewBag.Description3 = description3 ?? "";
            ViewBag.InfoOne = infoOne ?? ""; ViewBag.InfoTwo = infoTwo ?? "";
            ViewBag.PageSchema = pageSchema ?? ""; ViewBag.ReadMinutes = readMinutes ?? "";
            ViewBag.Faqs = existing is null ? new List<FaqItem>() : _content.PageFaqs("/guides/" + existing.Slug).ToList();
            ViewBag.FaqUndo = existing is null ? null : LoadUndo(AdminUndo.FaqScope("/guides/" + existing.Slug));
            return View(input);
        }

        BlogPost post;
        if (input.Id == 0)
        {
            post = input;
            post.PublishedAt = DateTime.UtcNow;
            _db.BlogPosts.Add(post);
        }
        else
        {
            post = existing ?? throw new InvalidOperationException();
            post.Title = input.Title;
            post.Heading = input.Heading;
            post.Slug = input.Slug;
            post.Excerpt = input.Excerpt;
            post.Body = input.Body;
            post.MetaDescription = input.MetaDescription;
            post.MetaKeywords = input.MetaKeywords;
            post.IsPublished = input.IsPublished;
            if (input.PublishedAt != default) post.PublishedAt = input.PublishedAt;
        }

        if (removeImage)
        {
            post.ImagePath = null;
        }

        if (imageError.Path is not null)
        {
            post.ImagePath = imageError.Path;
        }

        post.UpdatedAt = DateTime.UtcNow;

        // Alt text for the cover image (issue 7), keyed by slug; follows
        // the guide if its address changes.
        var now = DateTime.UtcNow;
        if (slugChanged && oldSlug is not null)
        {
            await DeleteContentAsync("guidealt", oldSlug);
        }

        await UpsertContentAsync("guidealt", post.Slug, (imageAlt ?? "").Trim(), now);

        // Extra editors + schema/read time for this guide (same screen).
        var guideUrl = "/guides/" + post.Slug;
        var cmspage = ContentSettingsService.CmsPageGroup;
        string GKey(string field) => ContentSettingsService.CmsKey(guideUrl, field);
        await UpsertContentAsync(cmspage, GKey("desc2"), (description2 ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, GKey("desc3"), (description3 ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, GKey("info1"), (infoOne ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, GKey("info2"), (infoTwo ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, GKey("schema"),
            ContentSettingsService.CleanSchemaJson(pageSchema) ?? "", now);
        await UpsertContentAsync(cmspage, GKey("readminutes"), (readMinutes ?? "").Trim(), now);
        await UpsertContentAsync(cmspage, GKey("metakeywords"), post.MetaKeywords, now);

        await _db.SaveChangesAsync();
        await NotifyAsync(input.Id == 0 ? "Added" : "Updated", $"Guide {(input.Id == 0 ? "added" : "updated")}: {post.Title}", "/admin/guides");
        TempData["Saved"] = $"Guide saved: {post.Title}";
        return RedirectToAction(nameof(Guides));
    }

    [HttpPost("/admin/guides/delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteGuide(int id)
    {
        var post = await _db.BlogPosts.FindAsync(id);
        if (post is not null)
        {
            var title = post.Title;
            _db.BlogPosts.Remove(post);
            await _db.SaveChangesAsync();
            await NotifyAsync("Deleted", $"Guide deleted: {title}", "/admin/guides");
        }

        return RedirectToAction(nameof(Guides));
    }

    [HttpGet("/admin/seo")]
    public IActionResult SeoRedirect() => Redirect("/admin/pages/edit/home/home");

    public async Task<IActionResult> Seo()
    {
        ViewData["Title"] = "SEO Settings";
        var settings = await _db.SiteSettings.FindAsync(1) ?? new SiteSetting { Id = 1 };
        // Show what is actually live on the homepage: the admin-saved
        // home seo.* values, else the shipped homepage text. (The seeded
        // SiteSettings title was never what the homepage rendered.)
        settings.SiteTitle = _content.Get("home", "seo.title", HomeController.DefaultTitle);
        settings.MetaDescription = _content.Get("home", "seo.description", HomeController.DefaultDescription);
        settings.MetaKeywords = _content.Get("home", "seo.keywords", HomeController.DefaultKeywords);
        return View(settings);
    }

    [HttpPost("/admin/seo")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Seo(SiteSetting input)
    {
        input.SiteTitle = input.SiteTitle.Trim();
        input.MetaDescription = input.MetaDescription.Trim();
        input.MetaKeywords = input.MetaKeywords.Trim();
        if (input.SiteTitle.Length == 0 || input.MetaDescription.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Title and description are required.");
            ViewData["Title"] = "SEO Settings";
            return View(input);
        }

        var settings = await _db.SiteSettings.FindAsync(1);
        if (settings is null)
        {
            input.Id = 1;
            _db.SiteSettings.Add(input);
        }
        else
        {
            settings.SiteTitle = input.SiteTitle;
            settings.MetaDescription = input.MetaDescription;
            settings.MetaKeywords = input.MetaKeywords;
        }

        // Write the keys the homepage actually reads, so saving here
        // changes the live homepage title/description/keywords.
        var now = DateTime.UtcNow;
        await UpsertContentAsync("home", "seo.title", input.SiteTitle, now);
        await UpsertContentAsync("home", "seo.description", input.MetaDescription, now);
        await UpsertContentAsync("home", "seo.keywords", input.MetaKeywords, now);
        await _db.SaveChangesAsync();
        TempData["Saved"] = "SEO settings saved — the homepage now uses them.";
        return RedirectToAction(nameof(Seo));
    }

    /// <summary>Best-effort WebP conversion via ffmpeg (AB-24). Returns
    /// the new file name, or null when ffmpeg is missing/fails, in which
    /// case the validated original is stored instead.</summary>
    private static async Task<string?> TryConvertToWebPAsync(
        byte[] bytes, string extension, string folder, string stem, int width)
    {
        var input = System.IO.Path.Combine(folder, stem + ".tmp" + extension);
        var outputName = stem + ".webp";
        var output = System.IO.Path.Combine(folder, outputName);
        try
        {
            await System.IO.File.WriteAllBytesAsync(input, bytes);
            var scale = width > 1600 ? "-vf scale=1600:-2 " : "";
            var psi = new System.Diagnostics.ProcessStartInfo("ffmpeg",
                $"-y -v error -i \"{input}\" {scale}-c:v libwebp -quality 80 \"{output}\"")
            {
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = System.Diagnostics.Process.Start(psi);
            if (process is null) return null;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(timeout.Token);
            if (process.ExitCode != 0 || !System.IO.File.Exists(output)
                || new FileInfo(output).Length == 0)
            {
                if (System.IO.File.Exists(output)) System.IO.File.Delete(output);
                return null;
            }

            return outputName;
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (System.IO.File.Exists(input)) System.IO.File.Delete(input); } catch { }
        }
    }

    private async Task<(string? Path, string? Error)> SaveImageAsync(IFormFile? cover)
    {
        if (cover is null || cover.Length == 0)
        {
            return (null, null);
        }

        var extension = System.IO.Path.GetExtension(cover.FileName).ToLowerInvariant();
        if (extension is not ".jpg" and not ".jpeg" and not ".png" and not ".webp")
        {
            return (null, "Use a JPG, PNG, or WebP image.");
        }

        if (cover.Length > 2_000_000)
        {
            return (null, "Images must be under 2 MB.");
        }

        // AB-24: validate by magic bytes (a renamed non-image is
        // rejected), cap pixel count (decompression bombs), strip JPEG
        // EXIF, and convert to WebP capped at 1600px when ffmpeg is
        // available on the server; otherwise keep the validated original.
        using var buffer = new MemoryStream();
        await cover.CopyToAsync(buffer);
        var bytes = buffer.ToArray();
        var size = ImageInfo.Parse(bytes);
        if (size is null || size.Value.Width <= 0 || size.Value.Height <= 0)
        {
            return (null, "That file is not a valid JPG, PNG, or WebP image.");
        }

        if ((long)size.Value.Width * size.Value.Height > 40_000_000)
        {
            return (null, "Image dimensions are too large.");
        }

        bytes = ImageInfo.StripJpegMetadata(bytes);

        var folder = System.IO.Path.Combine(_env.WebRootPath, "uploads");
        Directory.CreateDirectory(folder);
        var stem = Guid.NewGuid().ToString("N");
        var webp = await TryConvertToWebPAsync(bytes, extension, folder, stem, size.Value.Width);
        if (webp is not null)
        {
            return ("/uploads/" + webp, null);
        }

        var name = stem + extension;
        await System.IO.File.WriteAllBytesAsync(System.IO.Path.Combine(folder, name), bytes);
        return ("/uploads/" + name, null);
    }
}
