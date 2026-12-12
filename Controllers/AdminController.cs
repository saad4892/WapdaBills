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
        ViewBag.Guides = await _db.BlogPosts.CountAsync();
        ViewBag.ContentFields = ContentDefaults.TotalFields;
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
            Fields = def.Fields.Select(field => new ContentFieldForm
            {
                Key = field.Key,
                Label = field.Label,
                Value = stored.TryGetValue(field.Key, out var value) ? value : field.Default,
                Multiline = field.Multiline,
                Rows = field.Rows,
                Optional = field.Optional,
                Hint = field.Hint,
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
    public IActionResult Pages()
    {
        ViewData["Title"] = "Pages";
        return View(PageDefs());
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

    private PageEditForm BuildPageForm(PageDef page) => new()
    {
        Kind = page.Kind,
        Id = page.Id,
        DisplayName = page.DisplayName,
        Url = page.Url,
        HasFields = page.HasFields,
        Title = page.HasFields ? _content.Get(page.Group, page.TitleKey, PageFallback(page, "title")) : "",
        MetaDescription = page.HasFields ? _content.Get(page.Group, page.MetaKey, PageFallback(page, "meta")) : "",
        PageName = page.HasFields ? _content.Get(page.Group, page.PageNameKey, PageFallback(page, "pagename")) : "",
        HeroImage = page.HasFields ? _content.Get(page.Group, page.HeroKey, "") : "",
        Body = page.HasFields ? _content.Get(page.Group, page.BodyKey, "") : "",
        Faqs = _content.PageFaqs(page.Url).ToList(),
        RegionCardImages = RegionCardImageItems(page),
    };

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
        input.Title = (input.Title ?? "").Trim();
        input.MetaDescription = (input.MetaDescription ?? "").Trim();
        input.PageName = (input.PageName ?? "").Trim();
        input.Body = (input.Body ?? "").Trim();
        input.HeroImage = _content.Get(page.Group, page.HeroKey, "");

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

        var now = DateTime.UtcNow;
        // Blank means "use the shipped text": store it as blank, which
        // ContentSettingsService.Get treats as "no override" (fallback).
        await UpsertContentAsync(page.Group, page.TitleKey, input.Title, now);
        await UpsertContentAsync(page.Group, page.MetaKey, input.MetaDescription, now);
        await UpsertContentAsync(page.Group, page.PageNameKey, input.PageName, now);
        await UpsertContentAsync(page.Group, page.BodyKey, input.Body, now);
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
            new("bill-checker", "Electricity Bill Checker", "/", _content.NavImage(new NavLink("Electricity Bill Checker", "/"))),
        };
        items.AddRange(SiteNav.ToolLinks.Select(link =>
            new ToolImageItem(ContentSettingsService.ToolSlugFor(link) ?? "", link.Title, link.Href, _content.NavImage(link))));
        return items;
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
            return View(new BlogPost { IsPublished = true });
        }

        var post = await _db.BlogPosts.FindAsync(id);
        return post is null ? NotFound() : View(post);
    }

    [HttpPost("/admin/guides/edit/{id:int?}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditGuide(int? id, BlogPost input, IFormFile? cover, bool removeImage)
    {
        input.Title = input.Title.Trim();
        input.Heading = input.Heading?.Trim();
        input.Excerpt = input.Excerpt.Trim();
        input.Body = input.Body.Trim();
        input.MetaDescription = input.MetaDescription.Trim();
        input.MetaKeywords = input.MetaKeywords.Trim();
        input.Slug = Slugger.Make(string.IsNullOrWhiteSpace(input.Slug) ? input.Title : input.Slug);
        if (input.Title.Length == 0 || input.Body.Length == 0 || input.Slug.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Title and body are required.");
        }

        var slugTaken = await _db.BlogPosts.AnyAsync(post => post.Slug == input.Slug && post.Id != input.Id);
        if (slugTaken)
        {
            ModelState.AddModelError(nameof(input.Slug), "That address is already used.");
        }

        var imageError = await SaveImageAsync(cover);
        if (imageError.Error is not null)
        {
            ModelState.AddModelError(string.Empty, imageError.Error);
        }

        if (!ModelState.IsValid)
        {
            ViewData["Title"] = input.Id == 0 ? "New guide" : "Edit guide";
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
            post = await _db.BlogPosts.FindAsync(input.Id) ?? throw new InvalidOperationException();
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
        await _db.SaveChangesAsync();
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
        ViewData["Title"] = "Search listing";
        var settings = await _db.SiteSettings.FindAsync(1) ?? new SiteSetting { Id = 1 };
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
            ViewData["Title"] = "Search listing";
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

        await _db.SaveChangesAsync();
        TempData["Saved"] = "Search listing saved.";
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

        var folder = System.IO.Path.Combine(_env.WebRootPath, "media");
        Directory.CreateDirectory(folder);
        var name = $"{Guid.NewGuid():N}{extension}";
        await using var stream = System.IO.File.Create(System.IO.Path.Combine(folder, name));
        await cover.CopyToAsync(stream);
        return ("/media/" + name, null);
    }
}
