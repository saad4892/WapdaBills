using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    public AdminController(AppDbContext db, IConfiguration config, IWebHostEnvironment env, ContentSettingsService content)
    {
        _db = db;
        _config = config;
        _env = env;
        _content = content;
    }

    [HttpGet("/admin")]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Admin";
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
        ViewBag.RecentEdits = await _db.ContentSettings
            .Where(setting => setting.Group != AdminUndo.Group)
            .OrderByDescending(setting => setting.UpdatedAt)
            .Take(8)
            .ToListAsync();
        return View();
    }

    [HttpGet("/admin/content")]
    public IActionResult ContentGroups()
    {
        ViewData["Title"] = "Site content";
        return View(ContentDefaults.Groups);
    }

    [HttpGet("/admin/content/{group}")]
    public async Task<IActionResult> ContentGroup(string group)
    {
        var def = ContentDefaults.FindGroup(group);
        if (def is null)
        {
            return NotFound();
        }

        ViewData["Title"] = def.Title;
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

        // Guides — one per published blog post, so a guide created later
        // automatically gets the FAQs section. (Only published guides are
        // served on the front end, so only they are listed here.)
        foreach (var post in _db.BlogPosts.Where(p => p.IsPublished).OrderBy(p => p.Title).ToList())
        {
            pages.Add(new PageDef("guide", post.Slug, post.Title, "/guides/" + post.Slug, "", "", "", "", "", "", HasFields: false));
        }

        return pages;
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

    [HttpGet("/admin/pages")]
    public IActionResult Pages(string? kind)
    {
        var pages = PageDefs();
        ViewBag.FaqCounts = pages.ToDictionary(
            page => page.Url, page => _content.PageFaqs(page.Url).Count);
        if (!string.IsNullOrWhiteSpace(kind))
        {
            pages = pages.Where(page =>
                string.Equals(page.Kind, kind, StringComparison.OrdinalIgnoreCase)).ToList();
            ViewData["Title"] = kind.ToLowerInvariant() switch
            {
                "disco" => "DISCO Pages",
                "region" => "Region Pages",
                "tool" => "Tool Pages",
                "hub" => "Hub Pages",
                "guide" => "Guide Pages",
                _ => "CMS Pages",
            };
            ViewBag.Kind = kind;
        }
        else
        {
            ViewData["Title"] = "CMS Pages";
            ViewBag.Kind = "";
        }

        return View(pages);
    }

    // -- FAQs Manager (Phase 1 rebuild): every page and its FAQ count in
    // one place; editing itself stays on the page form (one canonical
    // writer, same pagefaqs rows the front end reads).
    [HttpGet("/admin/faqs")]
    public IActionResult Faqs()
    {
        ViewData["Title"] = "FAQs Manager";
        var rows = PageDefs()
            .Select(page => (Page: page, Faqs: _content.PageFaqs(page.Url)))
            .ToList();
        ViewBag.TotalFaqs = rows.Sum(row => row.Faqs.Count);
        return View(rows);
    }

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
                        $"/{folder}/{file.Name}", file.Name, file.Length, file.LastWriteTimeUtc, legacy));
                }
            }
        }

        return items.OrderByDescending(item => item.ModifiedUtc).ToList();
    }

    [HttpGet("/admin/media")]
    public IActionResult Media()
    {
        ViewData["Title"] = "Media / Images";
        return View(MediaFiles());
    }

    [HttpPost("/admin/media/upload")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MediaUpload(IFormFile? image)
    {
        var (path, error) = await SaveImageAsync(image);
        TempData[error is null ? "Saved" : "MediaError"] =
            error ?? $"Image uploaded to the server: {path} — copy this URL wherever it is needed.";
        return RedirectToAction(nameof(Media));
    }

    [HttpPost("/admin/media/delete")]
    [ValidateAntiForgeryToken]
    public IActionResult MediaDelete(string? url)
    {
        // Only plain filenames inside /uploads or /media may be deleted —
        // never a path, so nothing outside those folders can be touched.
        var name = System.IO.Path.GetFileName(url ?? "");
        var folder = (url ?? "").StartsWith("/media/", StringComparison.Ordinal) ? "media" : "uploads";
        var full = System.IO.Path.Combine(_env.WebRootPath, folder, name);
        if (name.Length > 0 && System.IO.File.Exists(full))
        {
            System.IO.File.Delete(full);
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
    public IActionResult EditPage(string kind, string id)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        ViewData["Title"] = $"Edit page — {page.DisplayName}";
        return View(BuildPageForm(page));
    }

    private PageEditForm BuildPageForm(PageDef page)
    {
        // Issue 3: the form shows only what the team actually wrote. When
        // nothing is stored (or the stored row still holds the shipped
        // text), the field is empty and the shipped text is shown greyed
        // underneath — "leave empty and this text stays live" — so nobody
        // thinks the page is empty.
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
        var pageNameFallback = page.HasFields ? PageFallback(page, "pagename") : "";
        return new PageEditForm
        {
            Kind = page.Kind,
            Id = page.Id,
            DisplayName = page.DisplayName,
            Url = page.Url,
            HasFields = page.HasFields,
            Title = page.HasFields ? Written(page.TitleKey, titleFallback) : "",
            MetaDescription = page.HasFields ? Written(page.MetaKey, metaFallback) : "",
            PageName = page.HasFields ? Written(page.PageNameKey, pageNameFallback) : "",
            TitleFallback = titleFallback,
            MetaFallback = metaFallback,
            PageNameFallback = pageNameFallback,
            HeroImage = page.HasFields ? _content.Stored(page.Group, page.HeroKey) ?? "" : "",
            HeroAlt = page.HasFields ? _content.Stored(page.Group, page.HeroKey + ".alt") ?? "" : "",
            Body = page.HasFields ? _content.Stored(page.Group, page.BodyKey) ?? "" : "",
            Faqs = _content.PageFaqs(page.Url).ToList(),
            RegionCardImages = RegionCardImageItems(page),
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
            return new RegionCardImageItem(card.Slug, card.Name, hasCustom ? stored : card.DefaultImage, hasCustom);
        }).ToList();
    }

    [HttpPost("/admin/pages/edit/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPagePost(string kind, string id, PageEditForm input, IFormFile? hero, bool removeHero)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        ViewData["Title"] = $"Edit page — {page.DisplayName}";
        input.Kind = page.Kind;
        input.Id = page.Id;
        input.DisplayName = page.DisplayName;
        input.Url = page.Url;
        input.HasFields = page.HasFields;
        input.Title = (input.Title ?? "").Trim();
        input.MetaDescription = (input.MetaDescription ?? "").Trim();
        input.PageName = (input.PageName ?? "").Trim();
        input.Body = (input.Body ?? "").Trim();
        input.HeroAlt = (input.HeroAlt ?? "").Trim();
        input.TitleFallback = PageFallback(page, "title");
        input.MetaFallback = PageFallback(page, "meta");
        input.PageNameFallback = PageFallback(page, "pagename");
        input.Faqs = _content.PageFaqs(page.Url).ToList();
        input.RegionCardImages = RegionCardImageItems(page);
        input.Undo = LoadUndo(AdminUndo.PageScope(page.Kind, page.Id));
        input.FaqUndo = LoadUndo(AdminUndo.FaqScope(page.Url));
        input.HeroImage = _content.Stored(page.Group, page.HeroKey) ?? "";

        if (hero is not null && hero.Length > 0)
        {
            var (path, error) = await SaveImageAsync(hero);
            if (error is not null)
            {
                ModelState.AddModelError(string.Empty, error);
            }
            else if (path is not null)
            {
                input.HeroImage = path;
            }
        }
        else if (removeHero)
        {
            input.HeroImage = null;
        }

        if (!ModelState.IsValid)
        {
            return View("EditPage", input);
        }

        // Issue 9: snapshot previous values for one-level undo.
        await SnapshotAsync(
            AdminUndo.PageScope(page.Kind, page.Id),
            $"{page.DisplayName} page",
            new[]
            {
                (page.Group, page.TitleKey), (page.Group, page.MetaKey),
                (page.Group, page.PageNameKey), (page.Group, page.BodyKey),
                (page.Group, page.HeroKey), (page.Group, page.HeroKey + ".alt"),
            });

        var now = DateTime.UtcNow;
        // Blank means "use the shipped text": store it as blank, which
        // ContentSettingsService.Get treats as "no override" (fallback).
        await UpsertContentAsync(page.Group, page.TitleKey, input.Title, now);
        await UpsertContentAsync(page.Group, page.MetaKey, input.MetaDescription, now);
        await UpsertContentAsync(page.Group, page.PageNameKey, input.PageName, now);
        await UpsertContentAsync(page.Group, page.BodyKey, input.Body, now);
        await UpsertContentAsync(page.Group, page.HeroKey + ".alt", input.HeroAlt, now);
        if (input.HeroImage is null)
        {
            await DeleteContentAsync(page.Group, page.HeroKey);
        }
        else if (hero is not null && hero.Length > 0)
        {
            await UpsertContentAsync(page.Group, page.HeroKey, input.HeroImage, now);
        }

        await _db.SaveChangesAsync();
        TempData["Saved"] = $"{page.DisplayName} saved.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    // -- Per-page FAQs (Saad 2026-12-11): the FAQs section at the bottom of
    // every Admin → Pages form. One row per page in ContentSettings
    // ("pagefaqs", key = page URL, value = JSON array of { Question, Answer }).
    // Bulk paste: blocks separated by blank lines; odd blocks are questions,
    // even blocks are answers (a multi-line answer stays one block).
    [HttpPost("/admin/pages/faq/add/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqAdd(string kind, string id, string? question, string? answer)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = _content.PageFaqs(page.Url).ToList();
        question = (question ?? "").Trim();
        answer = (answer ?? "").Trim();
        if (question.Length == 0 || answer.Length == 0)
        {
            TempData["FaqError"] = "Add both a question and an answer.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
        }

        faqs.Add(new FaqItem(question, answer));
        await SavePageFaqsAsync(page, faqs);
        TempData["Saved"] = "FAQ added.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    [HttpPost("/admin/pages/faq/bulk/{kind}/{id}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqBulk(string kind, string id, string? bulkText)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var (parsed, skipped) = ContentSettingsService.ParseBulkFaqs(bulkText);
        if (parsed.Count == 0)
        {
            TempData["FaqError"] = "Nothing to add — paste a question, a blank line, then its answer, then a blank line, then the next question.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
        }

        var faqs = _content.PageFaqs(page.Url).ToList();
        faqs.AddRange(parsed);
        await SavePageFaqsAsync(page, faqs);
        TempData["Saved"] = skipped == 0
            ? $"{parsed.Count} FAQ(s) added."
            : $"{parsed.Count} FAQ(s) added; {skipped} block(s) skipped (a question with no answer).";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    [HttpPost("/admin/pages/faq/edit/{kind}/{id}/{index:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqEdit(string kind, string id, int index, string? question, string? answer)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = _content.PageFaqs(page.Url).ToList();
        if (index < 0 || index >= faqs.Count)
        {
            return NotFound();
        }

        question = (question ?? "").Trim();
        answer = (answer ?? "").Trim();
        if (question.Length == 0 || answer.Length == 0)
        {
            TempData["FaqError"] = "A FAQ needs both a question and an answer.";
            return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
        }

        faqs[index] = new FaqItem(question, answer);
        await SavePageFaqsAsync(page, faqs);
        TempData["Saved"] = "FAQ updated.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    [HttpPost("/admin/pages/faq/delete/{kind}/{id}/{index:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PageFaqDelete(string kind, string id, int index)
    {
        var page = FindPage(kind, id);
        if (page is null)
        {
            return NotFound();
        }

        var faqs = _content.PageFaqs(page.Url).ToList();
        if (index < 0 || index >= faqs.Count)
        {
            return NotFound();
        }

        faqs.RemoveAt(index);
        await SavePageFaqsAsync(page, faqs);
        TempData["Saved"] = "FAQ deleted.";
        return RedirectToAction(nameof(EditPage), new { kind = page.Kind, id = page.Id });
    }

    /// <summary>Writes a page's FAQ list. An empty list deletes the row, so the page falls back to its shipped FAQs (or none).</summary>
    private async Task SavePageFaqsAsync(PageDef page, IReadOnlyList<FaqItem> faqs)
    {
        var key = ContentSettingsService.NormalizePageUrl(page.Url);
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
        }

        await _db.SaveChangesAsync();
        if (errors.Count > 0)
        {
            TempData["RegionImageError"] = string.Join(" ", errors)
                + (changed > 0 ? $" {changed} other region image(s) saved." : "");
        }
        else
        {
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
        ViewData["Title"] = "Tool images";
        return View(ToolImageItems());
    }

    [HttpPost("/admin/tools")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToolsPost()
    {
        ViewData["Title"] = "Tool images";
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
                    await UpsertContentAsync("providers", $"nav.tool.{item.Slug}.image", path, now);
                    changed++;
                }
            }
            else if (Request.Form.TryGetValue($"remove_{item.Slug}", out var remove) && remove == "true")
            {
                await DeleteContentAsync("providers", $"nav.tool.{item.Slug}.image");
                changed++;
            }

            // Alt text (issue 7): saved whether or not a new image came with it.
            if (Request.Form.TryGetValue($"alt_{item.Slug}", out var alt))
            {
                var altText = alt.ToString().Trim();
                if (!string.Equals(altText, item.AltText, StringComparison.Ordinal))
                {
                    await UpsertContentAsync("providers", $"nav.tool.{item.Slug}.image.alt", altText, now);
                    changed++;
                }
            }
        }

        if (!ModelState.IsValid)
        {
            return View("Tools", ToolImageItems());
        }

        await _db.SaveChangesAsync();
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
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(Index));
        }

        ViewData["Title"] = "Admin login";
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost("/admin/login")]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl)
    {
        var expectedUser = _config["Admin:Username"] ?? "";
        var expectedPassword = _config["Admin:Password"] ?? "";
        var userOk = string.Equals(username?.Trim(), expectedUser, StringComparison.Ordinal);
        var passwordOk = string.Equals(password, expectedPassword, StringComparison.Ordinal);
        if (!userOk || !passwordOk || expectedPassword.Length == 0)
        {
            ViewData["Title"] = "Admin login";
            ViewData["Error"] = "Those details do not match.";
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, expectedUser)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/admin/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [HttpGet("/admin/guides")]
    public async Task<IActionResult> Guides()
    {
        ViewData["Title"] = "Manage guides";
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
        return View(post);
    }

    [HttpPost("/admin/guides/edit/{id:int?}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditGuide(int? id, BlogPost input, IFormFile? cover, bool removeImage,
        string? imageAlt, bool slugAck)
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

        await _db.SaveChangesAsync();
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
            _db.BlogPosts.Remove(post);
            await _db.SaveChangesAsync();
        }

        return RedirectToAction(nameof(Guides));
    }

    [HttpGet("/admin/seo")]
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

        // Images are files on the server (wwwroot/uploads, like Dogzora);
        // only the returned URL is stored in the database / article HTML.
        var folder = System.IO.Path.Combine(_env.WebRootPath, "uploads");
        Directory.CreateDirectory(folder);
        var name = $"{Guid.NewGuid():N}{extension}";
        await using var stream = System.IO.File.Create(System.IO.Path.Combine(folder, name));
        await cover.CopyToAsync(stream);
        return ("/uploads/" + name, null);
    }
}
