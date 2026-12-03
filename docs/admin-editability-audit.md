# Admin-editability audit — iWAPDA Bills (head `95ba080`)

- **Date:** 2026-12-04. **Scope:** what can be edited from the admin panel today vs what is hardcoded, as the foundation for the "make EVERYTHING editable" phase.
- **Repo:** `~/workspace/wapda-bills/`, branch `main`, head `95ba080`, working tree clean.
- **Sources read in full:** `Controllers/AdminController.cs` (332 lines), `Models/SiteSetting.cs`, `Models/BlogPost.cs`, `Models/JobListing.cs`, `Models/ContactMessage.cs`, `Data/AppDbContext.cs`, `Services/ContentSeeder.cs`, `Services/SeoFilter.cs`, `Services/SiteContent.cs`, `Services/DiscoCatalog.cs`, `Services/SiteNav.cs`, `Services/LegalContent.cs`, `Services/RegionalHubContent.cs`, `Services/PitcBillService.cs`, all 36 `.cshtml` views (with line numbers), `wwwroot/js/site.js`, `appsettings.json`, `Program.cs`, and the public controllers (`HomeController`, `InfoController`, `BlogController`, `JobsController`, `SeoPagesController`, `BillController`).
- **How the admin was checked:** the public `/admin/login` page was rendered and screenshotted (`docs/screenshots-v2-audit/admin-login-*.png`, HTTP 200). The signed-in screens (dashboard, guides, careers, SEO) **could not be rendered** — the shipped config makes login impossible (see §5). Their editable surface is therefore documented from the controller + view source, not from a live render; every field below is traced from an action to a form field to a consuming view.
- **Convention in this note:** "editable" = changeable from a signed-in admin screen today. "Seeded" = inserted once by `ContentSeeder` at first run; seeded guide/job content *is* editable afterwards via the admin screens, but seeded *copy in code* (site settings, FAQ text, DISCO names…) is not.

## 1. The settings mechanism — it is NOT key-value, and it does not fit

`Models/SiteSetting.cs` is a **single-row table with exactly 3 fixed string columns** (verified):

| Line | Column | Type |
|---|---|---|
| `SiteSetting.cs:5` | `Id` | `int` (always 1) |
| `SiteSetting.cs:7` | `SiteTitle` | `string` |
| `SiteSetting.cs:9` | `MetaDescription` | `string` |
| `SiteSetting.cs:11` | `MetaKeywords` | `string` |

- `Data/AppDbContext.cs` exposes 4 DbSets: `BlogPosts`, `JobListings`, `SiteSettings`, `ContactMessages`. There is no key-value table, no settings-group table, no page-copy table.
- **Extending this model to "all copy" does not fit:** every new editable string would need a new column + a migration + a new form field + a new consumption point. For the ~370 hardcoded strings in §3, that means ~370 columns — unworkable.
- **What is needed instead:** a new grouped key-value model (e.g. `PageCopy` / `ContentBlock`: `Group` + `Key` + `Value`, seeded with the defaults listed in §3, editable from one admin screen per group, consumed by views through a helper). The existing `SiteSetting` row can be folded into it as the `seo` group, or left alone. Do **not** extend `SiteSetting` column-by-column.
- Seeded values (`Services/ContentSeeder.cs:10–17`): SiteTitle "Pakistan Electricity Bills | LESCO, MEPCO, FESCO and every DISCO"; MetaDescription "Check a duplicate electricity bill for LESCO, MEPCO, FESCO, GEPCO, IESCO, PESCO, HAZECO, HESCO, SEPCO, QESCO and TESCO. One reference-number lookup for every WAPDA distribution company in Pakistan."; MetaKeywords "Pakistan electricity bill, LESCO bill online, MEPCO duplicate bill, FESCO bill check, IESCO bill, GEPCO bill, PESCO bill, HESCO bill, SEPCO bill, QESCO bill, TESCO bill, HAZECO bill, WAPDA reference number, K-Electric". Note "HAZECO" here vs "HAZECO/HAZECO" — the seeder spells it HAZECO; `DiscoCatalog` spells the company HAZECO too; the home hero lead says "HAZECO" (`Index.cshtml:40`). The spelling is consistent inside the code; it is only a brand question if the real company name differs.

## 2. List A — already editable from the admin panel today

Only **3 admin screens** exist, plus a dashboard that shows counts. Nothing else on the public site is editable.

### A1. Site SEO (3 fields) — `/admin/seo` — ⚠️ effectively dead (renders nowhere)

| Admin screen | Route / action | Fields (form) | View that consumes it |
|---|---|---|---|
| "Search listing" | `GET /admin/seo` (`AdminController.cs:300`), `POST /admin/seo` (`AdminController.cs:309`) | `SiteTitle`, `MetaDescription`, `MetaKeywords` (`Views/Admin/Seo.cshtml`) | **None, in practice** — see below |

- **Consumption path:** `Services/SeoFilter.cs:92–100` applies the settings only as a *fallback* (`ViewData["Title"] ??= settings.SiteTitle`, same for Description/Keywords). **Every public controller sets `ViewData["Title"]` / `["Description"]` / `["Keywords"]` explicitly** — `HomeController.cs:12–16` (home), `InfoController.cs` (FAQs, FindNumber, Offices, Resources), `BlogController.cs:19` (guides index), `JobsController.cs:19` (careers index), `SeoPagesController.cs` (all DISCO/region/tool/guide pages, via `SetMeta` `L271–276`), `BillController` (Result/Missing/Ke), `Error.cshtml` — so the fallback **never fires on any route found in the codebase**. The one editable setting on the site never renders anywhere. This is the single most important finding for the "make everything editable" phase: the plumbing exists, but the fallback design makes it unreachable; a new copy model must be consumed *directly* by views, not as a fallback.
- The dashboard (`/admin`, `Views/Admin/Index.cshtml`) even tells the admin the SEO settings are "the search description that appears on the home page" — that is not true of any route today.

### A2. Guides (blog posts) — `/admin/guides`, `/admin/guides/edit/{id?}` — fully editable

| Field | Admin form (`Views/Admin/EditGuide.cshtml`) | Consuming view |
|---|---|---|
| Title | text input | `Views/Blog/Index.cshtml` (card), `Views/Blog/Detail.cshtml` (H1), home `LatestContent` (`Views/Shared/Components/LatestContent/Default.cshtml`) |
| Slug | text input | URL `/guides/{slug}` |
| Excerpt | textarea | `Blog/Index.cshtml` (card), `Blog/Detail.cshtml` (lead, duplicates first paragraph — see design audit §6) |
| Body | textarea (plain text; `##` headings / `-` bullets converted by `Services/PlainText.ToHtml`) | `Blog/Detail.cshtml` |
| MetaDescription | text input | `<meta name="description">` via `BlogController` |
| MetaKeywords | text input | `<meta name="keywords">` |
| ImagePath | file upload ≤ 2 MB (jpg/jpeg/png/webp → `wwwroot/media/`) | `Blog/Index.cshtml` (card image, when set) |
| IsPublished | checkbox | filters `/guides` and home LatestContent |
| PublishedAt | set automatically on create | date pill on cards (`Blog/Index.cshtml:21`) |

- Actions: `AdminController.cs:88` (list), `:96` (edit GET), `:110` (edit POST, incl. image upload + `removeImage`), `:177` (delete). 4 guides seeded (`ContentSeeder.cs:21–102`); home shows the latest 3.

### A3. Career notices (job listings) — `/admin/careers`, `/admin/careers/edit/{id?}` — fully editable

| Field | Admin form (`Views/Admin/EditCareer.cshtml`) | Consuming view |
|---|---|---|
| Title | text input | `Views/Jobs/Index.cshtml`, `Views/Jobs/Detail.cshtml`, home LatestContent |
| Organization | text input | `Jobs/Index.cshtml`, `Jobs/Detail.cshtml` |
| Location | text input | same |
| EmploymentType ("Label") | text input | same |
| Summary | textarea | `Jobs/Index.cshtml` (card) |
| Body | textarea (same `##`/`-` plain-text conversion) | `Jobs/Detail.cshtml` |
| ApplyUrl | text input | `Jobs/Detail.cshtml` ("Apply" link) |
| Deadline | date input | `Jobs/Index.cshtml` (card), `Jobs/Detail.cshtml` |
| MetaDescription / MetaKeywords | text inputs | `<meta>` via `JobsController` |
| ImagePath | file upload (same rules as guides) | `Jobs/Index.cshtml` (when set) |
| IsPublished | checkbox | filters `/careers` and home LatestContent |

- Actions: `AdminController.cs:190` (list), `:198` (edit GET), `:212` (edit POST), `:287` (delete). 4 notices seeded (`ContentSeeder.cs:104–180`); home shows the latest 3.

### A4. What is stored but NOT editable / NOT viewable in admin

| Item | Where it lands | Admin surface |
|---|---|---|
| Contact form submissions | `ContactMessage` rows in SQLite (`SeoPagesController.cs:230–256` POST `/contact-us`) | **None** — no inbox screen, no list, no reply. Messages are write-only. |
| Dashboard counts | `/admin` (`AdminController.cs:28`, `Views/Admin/Index.cshtml`) shows `ViewBag.Guides` / `ViewBag.Jobs` counts + links | Read-only counts only. Copy on the page: "Content desk", "Publish guides, career notices, and the search description that appears on the home page." |

### A5. Summary of List A

| Editable group | Fields | Consuming views | Renders live? |
|---|---|---|---|
| Site SEO (`SiteSetting`, Id=1) | 3 | (fallback only — never fires) | **No** |
| Guides (`BlogPost`) | 9 | `/guides`, `/guides/{slug}`, home LatestContent | Yes |
| Career notices (`JobListing`) | 12 | `/careers`, `/careers/{id}`, home LatestContent | Yes |
| Contact messages | — (stored only) | — | No admin view |

**Editable total: 3 admin screens, 24 fields, covering 2 content types + 1 dead SEO fallback. Everything in §3 is outside the admin panel.**

## 3. List B — hardcoded in views / services / controllers

Every row below is a literal string (or a set of literals) in the shipped code. File + line + current text are given so the "make everything editable" phase can seed each one verbatim. Counts at the end of each subsection are the rows in that table; the grand total is in §7.

### B1. Brand, header, footer, layout shell

| # | File:line | Current text |
|---|---|---|
| B1.1 | `Views/Shared/_SiteHeader.cshtml:12,19` | Brand link title "iWAPDA Bills — Pakistan electricity bill checker"; brand wordmark "iWAPDA Bills" |
| B1.2 | `Views/Shared/_SiteHeader.cshtml:20` | Tagline "Pakistan electricity lookup" |
| B1.3 | `Views/Shared/_SiteHeader.cshtml:22–26` | Nav trigger labels: "DISCOs", "By Region", "Calculators & Utilities", "Guides & Support" (also `Services/SiteNav.cs:231–237`) |
| B1.4 | `Views/Shared/_SiteHeader.cshtml:34` | CTA "Check bill" |
| B1.5 | `Views/Shared/_SiteFooter.cshtml:4,11` | Footer brand "iWAPDA Bills" (link title "iWAPDA Bills — home") |
| B1.6 | `Views/Shared/_SiteFooter.cshtml:12` | Footer tagline "Free public utility helper for DISCO duplicate bills" |
| B1.7 | `Views/Shared/_SiteFooter.cshtml:15–17` | Mission paragraph: "iWAPDA Bills is a free online utility platform where you can check duplicate electricity bills online for all DISCOs (distribution companies) in Pakistan. Our mission is to provide quick and easy access to duplicate bills from various distribution companies, eliminating the need to visit offices or stand in long queues." |
| B1.8 | `Views/Shared/_SiteFooter.cshtml:18–20` | Disclaimer: "Disclaimer: This website is a privately owned informational platform created to assist consumers in checking publicly available duplicate electricity bills online. This website is NOT affiliated with, endorsed by, or connected to WAPDA, NEPRA, or any Government Distribution Company (LESCO, MEPCO, IESCO, K-Electric, PESCO, FESCO, GEPCO, HESCO, SEPCO, QESCO). All brand logos and names belong to their respective official owners." |
| B1.9 | `Views/Shared/_SiteFooter.cshtml:22–51` | Footer column titles + all links: "Popular DISCOs" (7 links), "Tools & Guides" (6), "Regional Utility Portals" (5), "Legal & Policy" (5) — titles also in `SiteNav.cs:239–269` |
| B1.10 | `Views/Shared/_SiteFooter.cshtml:55` | "© {year} iWAPDA Bills. All rights reserved." |
| B1.11 | `Views/Shared/_SiteFooter.cshtml:57–60` | Meta-row quick links: "Terms of Use", "Privacy Policy", "About Us", "Contact Us" |
| B1.12 | `Views/Shared/_Layout.cshtml:6,19` | Fallback `<title>` "iWAPDA Bills" (when no ViewData title) |
| B1.13 | `Views/Shared/_Layout.cshtml:7,20` | Fallback meta description "Check duplicate electricity bills online for LESCO, MEPCO, IESCO, K-Electric, PESCO, FESCO, GEPCO, HESCO, SEPCO and QESCO." |
| B1.14 | `Views/Shared/_Layout.cshtml:8` | Fallback meta keywords (same DISCO list) |
| B1.15 | `Views/Shared/_Layout.cshtml:31–46` | Signed-in admin strip text: "Admin", "Admin desk", "Log out" |
| B1.16 | `Views/Shared/_Layout.cshtml` (noscript / back-to-top) | "Back to top" label (`wwwroot/css/site.css:774` styles it; text in the view) |

**B1 total: 16 rows.** Brand inconsistency to fix while seeding: UI says "iWAPDA Bills" but every `<title>` and all legal copy say "WAPDA Bills" (see §4).

### B2. Home hero + bill checker (`Views/Home/Index.cshtml`)

| # | File:line | Current text |
|---|---|---|
| B2.1 | `Index.cshtml:37` | Eyebrow "Free duplicate bill checker" |
| B2.2 | `Index.cshtml:38` | H1 "Check your electricity bill online in seconds" (gradient span on "electricity bill") |
| B2.3 | `Index.cshtml:40` | Lead "Fast, free, live duplicate bills for LESCO, MEPCO, IESCO, K-Electric, FESCO, PESCO, GEPCO, HESCO, SEPCO, and QESCO — plus HAZECO and TESCO." |
| B2.4 | `Index.cshtml:43` | CTA "Check your bill →" |
| B2.5 | `Index.cshtml:44` | CTA "Find reference number" |
| B2.6 | `Index.cshtml:46–63` | 4 trust chips: "Live data from PITC", "Free, forever", "No account needed", "All 12 DISCOs" |
| B2.7 | `Index.cshtml:75` | Card heading "Check your bill" |
| B2.8 | `Index.cshtml:76` | Card intro "Pick your distribution company, enter the number from your bill, and see the live duplicate." |
| B2.9 | `Index.cshtml:78` | Status pill "● Live" |
| B2.10 | `Index.cshtml:88` | Label "Distribution company" |
| B2.11 | `Index.cshtml:120` | Label "Reference / consumer number" |
| B2.12 | `Index.cshtml:128` | Placeholder "Enter 14-Digit Reference Number or 10-Digit Consumer ID" (also truncated at desktop — design audit §2) |
| B2.13 | `Index.cshtml:134` | Submit "Check Bill" |
| B2.14 | `Index.cshtml:137,163` | Hints "14-digit reference number or 10-digit consumer ID", "Select a company to see its reference number format." |
| B2.15 | `Index.cshtml:141` | "or" divider between the two number modes |
| B2.16 | `Index.cshtml:151` | Link "Where can I find my reference number?" |
| B2.17 | `Index.cshtml:158–160` | KE note: "K-Electric works differently — your account number is on the top of your bill." |
| B2.18 | `Index.cshtml:166–172` | Trust strip (4 cells): "12 — Distribution companies", "5 — Regions covered", "10–20 sec — Typical lookup time", "Rs 0 — Cost to check" |
| B2.19 | `Index.cshtml:181–183` | DISCO hub heading "Check your DISCO bill online" + lead "Select your distribution company below to check the latest duplicate bill." |
| B2.20 | `Index.cshtml:185–192` | Filter chips "All regions", "Punjab", "Islamabad", "Khyber Pakhtunkhwa", "Sindh", "Balochistan", "Kashmir & GB" |
| B2.21 | `Index.cshtml:194–229` | Per-DISCO card labels "Check bill", "Learn more" (×13 cards); AJKED card "Kashmir & GB" heading + "Learn more" only |
| B2.22 | `Index.cshtml:244–254` | Ref-help modal steps (4): "Find your 14-digit reference number…", "Enter it above…", "Check your bill…", "Save or print…" |

**B2 total: 22 rows** (B2.21 covers 13 cards' worth of repeated labels).

### B3. Home sections (`Views/Home/_HomeSections.cshtml`) — every section heading + body

| # | File:line | Current text |
|---|---|---|
| B3.1 | `_HomeSections.cshtml:4` | Eyebrow "Four steps" |
| B3.2 | `_HomeSections.cshtml:5` | H2 "How to check your bill online" |
| B3.3 | `_HomeSections.cshtml:6` | Lead "A four-step check that takes less than a minute — no account, no app, no fee." |
| B3.4 | `_HomeSections.cshtml:11–24` | 4 step titles + texts: "1. Pick your DISCO" / "2. Locate your reference number" / "3. Enter the number" / "4. View & print your bill" (+ one sentence each) |
| B3.5 | `_HomeSections.cshtml:36` | Eyebrow "Tools & calculators" |
| B3.6 | `_HomeSections.cshtml:37` | H2 "Useful tools & services" |
| B3.7 | `_HomeSections.cshtml:38` | Lead "Quick utilities for common bill questions — estimates, timings and tariff help." |
| B3.8 | `_HomeSections.cshtml:45–63` | 3 tool cards: "Bill Estimator / Calculator" + "Estimate your monthly electricity bill from units consumed."; "Peak Hours Timing" + "Check the current peak-hour schedule to plan heavy usage."; "Unit Rates & Tariff" + "See the per-unit electricity tariff and slab rates." (CTAs "Use tool →") |
| B3.9 | `_HomeSections.cshtml:71` | Eyebrow "Know your bill" |
| B3.10 | `_HomeSections.cshtml:72` | H2 "What makes up your electricity bill?" |
| B3.11 | `_HomeSections.cshtml:73–75` | Lead + "Tariff overview" ghost-button label |
| B3.12 | `_HomeSections.cshtml:80–120` | 6 charge rows: FPA "Fuel Price Adjustment — …"; NJ "Neelum–Jhelum Surcharge — …"; ED "Electricity Duty — …"; TV "TV Fee — …"; GST "General Sales Tax — …"; QTR "Quarterly Tariff Adjustment — …" (title + one-line explanation each) |
| B3.13 | `_HomeSections.cshtml:127` | Eyebrow "Answers" |
| B3.14 | `_HomeSections.cshtml:128` | H2 "Frequently asked questions" |
| B3.15 | `_HomeSections.cshtml:140` | "All questions" link label |

**B3 total: 15 rows** (B3.4 = 4 steps, B3.8 = 3 cards, B3.12 = 6 charges).

### B4. FAQ + resource data (`Services/SiteContent.cs`) — the whole FAQ corpus is hardcoded

| # | File:line | Current text |
|---|---|---|
| B4.1 | `SiteContent.cs:9–19` | Resources list — 8 items (title + URL + description each): "How to check LESCO bill", "How to check MEPCO bill", "How to find reference number", "Electricity bill calculator", "Peak hours timing", "Unit rates & tariff", "Bill payment methods", "Complaint helpline" |
| B4.2 | `SiteContent.cs:21–31` | FAQs (full page) — 8 Q&A pairs |
| B4.3 | `SiteContent.cs:33–50` | HomeFaqs — 5 Q&A pairs (different set from B4.2) |
| B4.4 | `SiteContent.cs:52–67` | Headquarters map — 12 cities (Lahore, Islamabad, Karachi, Rawalpindi, Faisalabad, Multan, Peshawar, Quetta, Gujranwala, Sialkot, Hyderabad, Sukkur) with office labels |

**B4 total: 4 rows / 33 items** (8 resources + 8 FAQs + 5 home FAQs + 12 cities). All 33 need to become editable rows in the new model (FAQ items individually; resources individually; HQ cities individually).

### B5. DISCO catalog + regions (`Services/DiscoCatalog.cs`, `Services/RegionalHubContent.cs`, `Services/SiteNav.cs`)

| # | File:line | Current text |
|---|---|---|
| B5.1 | `DiscoCatalog.cs:30–37` | 5 regions: "Punjab", "Sindh", "Khyber Pakhtunkhwa", "Balochistan", "Kashmir & GB" (+ descriptions) |
| B5.2 | `DiscoCatalog.cs:39–162` | 12 companies, each with ShortName / FullName / Regions / Coverage / Slug / Color: LESCO "Lahore Electric Supply Company", MEPCO "Multan Electric Power Company", IESCO "Islamabad Electric Supply Company", FESCO "Faisalabad Electric Supply Company", GEPCO "Gujranwala Electric Power Company", PESCO "Peshawar Electric Supply Company", HESCO "Hyderabad Electric Supply Company", SEPCO "Sukkur Electric Power Company", QESCO "Quetta Electric Supply Company", TESCO "Tribal Areas Electricity Supply Company", HAZECO "Hazara Electric Supply Company", K-Electric "K-Electric" |
| B5.3 | `RegionalHubContent.cs:154–251` | 5 regional hubs, each with H1 + MetaTitle + MetaDescription + MetaKeywords + Label + 2 intro paragraphs + 3 guide bullets (Punjab, Sindh, Khyber Pakhtunkhwa, Balochistan, Kashmir & GB) |
| B5.4 | `SiteNav.cs:182–197` | DiscoLandings — 13 landing-page titles + descriptions |
| B5.5 | `SiteNav.cs:199–206` | RegionLandings — 5 titles + descriptions |
| B5.6 | `SiteNav.cs:208–213` | ToolLinks — 3 titles + descriptions (Bill Estimator, Peak Hours, Tariff) |
| B5.7 | `SiteNav.cs:215–220` | GuideLinks — 3 titles + descriptions |
| B5.8 | `SiteNav.cs:222–229` | LegalLinks — 5 titles + descriptions |
| B5.9 | `SiteNav.cs:231–237` | PrimaryMenus — 4 labels ("DISCOs", "By Region", "Calculators & Utilities", "Guides & Support") |
| B5.10 | `SiteNav.cs:239–269` | FooterColumns — 4 titles + 23 link labels |

**B5 total: 10 rows / ~150 data points** (12 companies × 6 fields + 5 hubs × 9 fields + 13 + 5 + 3 + 3 + 5 + 4 + 27 nav items). The DISCO/region data is *structural* (it drives routes and the checker), not just copy — the editable model should cover the display fields (FullName, Coverage, descriptions, hub intros) while codes/slugs stay code-owned.

### B6. Legal copy (`Services/LegalContent.cs` + legal views)

| # | File:line | Current text |
|---|---|---|
| B6.1 | `LegalContent.cs:5` | `LastUpdated` — "October 20, 2026" (also rendered on the Contact page, where it does not belong — design audit §8) |
| B6.2 | `LegalContent.cs:6–31` | Disclaimer — 4 sections (headings + paragraphs) |
| B6.3 | `LegalContent.cs:32–74` | Privacy Policy — 10 sections |
| B6.4 | `LegalContent.cs:75–102` | Terms & Conditions — 7 sections |
| B6.5 | `LegalContent.cs:103–132` | About Us — 4 sections |
| B6.6 | `Views/SeoPages/About.cshtml:5, Disclaimer.cshtml, Privacy.cshtml, Terms.cshtml` | Page H1s "About Us", "Legal Disclaimer", "Privacy Policy", "Terms & Conditions"; eyebrow "Legal & policy" |
| B6.7 | `Views/Shared/_LegalHeader.cshtml:2–4` | "Last updated: October 20, 2026" line |
| B6.8 | `Views/Shared/_LegalNav.cshtml` | Rail heading "Legal pages" + the 5 legal links |

**B6 total: 8 rows / 25 sections.** Legal copy is the highest-risk hardcoded content for the admin phase: it needs an editable model with a *review* step, not a free-text box that can be edited by accident.

### B7. Page meta + headings set in controllers (every public page's title/description)

These are set in code, not in views — they are the reason the `SiteSetting` fallback never fires (§2, A1).

| # | File:line | Current text |
|---|---|---|
| B7.1 | `Controllers/HomeController.cs:12–16` | Home title "Check Electricity Bill Online in Pakistan | WAPDA Bills", description, keywords |
| B7.2 | `Controllers/InfoController.cs` | FAQs / FindNumber / Offices / Resources — title + description + keywords each (4 pages) |
| B7.3 | `Controllers/BlogController.cs:19` | Guides index title "Electricity Bill Guides | WAPDA Bills", description, keywords |
| B7.4 | `Controllers/JobsController.cs:19` | Careers index title "Latest Career Notices | WAPDA Bills", description, keywords |
| B7.5 | `Controllers/SeoPagesController.cs:48–54` | DiscoLanding meta composition: "{ShortName} Bill Online Check — {FullName} | WAPDA Bills" etc. |
| B7.6 | `SeoPagesController.cs:84–86` | RegionLanding meta composition |
| B7.7 | `SeoPagesController.cs:98–106` | BillCalculator: H1 "Bill Estimator", body "Enter your units on the official company portal after estimating…" |
| B7.8 | `SeoPagesController.cs:108–116` | PeakHours: H1 "Peak Hours Timing", body |
| B7.9 | `SeoPagesController.cs:118–126` | UnitRates: H1 "Unit Rates & Tariff", body |
| B7.10 | `SeoPagesController.cs:138–152` | OnlinePayment guide: H1 + 3 steps |
| B7.11 | `SeoPagesController.cs:153–167` | ComplaintHelpline guide: H1 + 3 steps |
| B7.12 | `SeoPagesController.cs:259–267` | Contact page meta (SetContactMeta) |
| B7.13 | `SeoPagesController.cs:271–276` | `SetMeta` helper — appends "\| WAPDA Bills" to every title |

**B7 total: 13 rows / ~45 strings** (each page = title + description + keywords, plus tool/guide bodies). In the new model these become per-page editable meta fields; the "\| WAPDA Bills" suffix is itself hardcoded and should be a setting (and will change if the brand decision in §4 goes the other way).

### B8. Bill flow copy (`Views/Bill/*`, `Controllers/BillController.cs`, `Services/PitcBillService.cs`, `wwwroot/js/site.js`)

| # | File:line | Current text |
|---|---|---|
| B8.1 | `Views/Bill/Result.cshtml:12–13` | Eyebrow "Bill result", H1 "Your duplicate bill is ready" |
| B8.2 | `Views/Bill/Result.cshtml:15` | Lead "This is the latest duplicate bill for the number you entered." |
| B8.3 | `Views/Bill/Result.cshtml:20–27` | "Pay before" / "Billing month" labels |
| B8.4 | `Views/Bill/Result.cshtml:34,39,42,47,51,55` | Stat labels: "Current bill", "Arrears", "Total payable", "Units consumed", "Due date", "Reference number" |
| B8.5 | `Views/Bill/Result.cshtml:61–64` | Buttons "Print bill", "Check another bill" |
| B8.6 | `Views/Bill/Missing.cshtml:10–15` | Eyebrow "Bill", H1 "This bill could not be opened.", body "We could not find a duplicate bill for the number you entered. Check the number and try again, or choose a different company." + buttons "Try again", "Go to home" |
| B8.7 | `Views/Bill/Ke.cshtml:11–17` | Eyebrow "K-Electric", H1 "K-Electric works differently", body + "Open K-Electric bill" |
| B8.8 | `Controllers/BillController.cs:30` | Validation message "Select a region and a company first." |
| B8.9 | `Services/PitcBillService.cs:91,96,186,346,356` | Error strings: "Bill not found", "Could not reach the billing service", "Invalid reference number", etc. |
| B8.10 | `wwwroot/js/site.js:103,119–120,127` | Client strings: "Checking bill…", "Please enter a valid reference number.", "Select a company first." |

**B8 total: 10 rows / ~25 strings.** Error/empty-state copy is user-facing and should be editable (or at least centrally defined) — today it lives in 4 different layers (view, controller, service, JS).

### B9. Remaining public views (Disco / Region / Guide / Tool / Legal / Contact / Info / Jobs / Blog / LatestContent / Error)

| # | File:line | Current text |
|---|---|---|
| B9.1 | `Views/SeoPages/Disco.cshtml:9,18,23,27,29,34` | "Check your {ShortName} bill online", coverage line (duplicated — design audit §3), "Check bill", "Learn more", "Related DISCOs", "View all DISCOs" |
| B9.2 | `Views/SeoPages/Region.cshtml:13,22,26,28,40,58–59,70,72,91,94,102,111–112,120` | Region H1, "Distribution companies in {Region}", "Check bill" / "{X} page" buttons, "Cities & towns", "Helplines, outages & load shedding", "Other regional portals", "No companies listed for this region yet." |
| B9.3 | `Views/SeoPages/Guide.cshtml:5,17–19` | H1, "How to pay your bill online", "Need help?", steps |
| B9.4 | `Views/SeoPages/Tool.cshtml:5,9–10,15` | Tool H1, body, "Jump to a DISCO", "Check your bill" |
| B9.5 | `Views/SeoPages/Legal.cshtml:4,17` | H1, "On this page" |
| B9.6 | `Views/SeoPages/Contact.cshtml:3,12–13,19–24,30,58` | Fallback emails (see B9.7), lead "Questions, corrections or feedback — send us a message.", "General email", "Privacy & legal email", TODO line (see below), "Thank you. Your message was received.", "Send message" |
| B9.7 | `appsettings.json` `Contact:PublicEmail` / `Contact:PrivacyEmail` | **Both are `privacy@example.com`** — placeholder addresses live on the public Contact page. These are config, not admin-editable, and not real addresses. |
| B9.8 | `Views/SeoPages/Contact.cshtml:24` | Live developer TODO: "Replace example.com addresses in site configuration before going live." — rendered to visitors (design audit §8, P0) |
| B9.9 | `Views/Info/Faqs.cshtml:5–7` | Eyebrow "FAQs", H1 "Frequently asked questions", lead |
| B9.10 | `Views/Info/FindNumber.cshtml:3–5,10–24,28–29` | Eyebrow "Find number", H1 "Find the reference number on your bill", 4 step titles + texts, "Check your bill" |
| B9.11 | `Views/Info/Offices.cshtml:3,6–7` | Eyebrow "Offices", H1 "Headquarters & regional offices", lead |
| B9.12 | `Views/Info/Resources.cshtml:3,6–7` | Eyebrow "Resources", H1 "Electricity bill resources", lead |
| B9.13 | `Views/Jobs/Index.cshtml:5,9–10` | Eyebrow "Careers", H1 "Latest career notices", lead "Open roles and notices from electricity companies and related organisations." |
| B9.14 | `Views/Jobs/Detail.cshtml:24,26` | "Apply now", "Back to all notices" |
| B9.15 | `Views/Blog/Index.cshtml:8–10` | Eyebrow "Guides & support", H1 "Electricity bill guides", lead |
| B9.16 | `Views/Blog/Detail.cshtml:4,16` | "All guides" back link, "Published" label |
| B9.17 | `Views/Shared/Components/LatestContent/Default.cshtml:10–11,29–30` | "Guides", "Careers" headings, "View all" links |
| B9.18 | `Views/Shared/_ServiceSections.cshtml` | (dead — see §6; its headings are not rendered) |
| B9.19 | `Views/Shared/Error.cshtml:11–13,19–20` | Eyebrow "Error", H1 "Something went wrong.", body "An unexpected error occurred. Please try again, or return to the home page." + "Go to home" |

**B9 total: 19 rows / ~60 strings.**

### B10. Admin-panel copy (hardcoded too — the admin's own UI text)

| # | File:line | Current text |
|---|---|---|
| B10.1 | `Views/Admin/Login.cshtml:8,15–16,19–20` | "iWAPDA Bills", "Admin desk", "Sign in to manage guides, career notices and the search listing.", labels "Username", "Password", button "Sign in" |
| B10.2 | `Views/Admin/Index.cshtml` | "Content desk", "Publish guides, career notices, and the search description that appears on the home page.", "Guides", "Career notices", "Search listing" |
| B10.3 | `Views/Admin/Seo.cshtml` | "Search listing", "Site title", "Meta description", "Meta keywords", "Save listing" |
| B10.4 | `Views/Admin/Guides.cshtml` / `Careers.cshtml` | "Guides" / "Career notices", "New guide" / "New notice", "Edit", "Delete", "Published" / "Draft" |
| B10.5 | `Views/Admin/EditGuide.cshtml` / `EditCareer.cshtml` | "Save guide" / "Save notice", "Delete guide" / "Delete notice", field hints ("Plain text — use ## for headings and - for bullets.") |

**B10 total: 5 rows / ~25 strings.** Admin UI copy is lower priority than public copy, but it is part of "everything editable" if the brief is taken literally.

## 4. Brand naming — a decision the editable phase must settle first

The brand is spelled two ways in shipped code:

| Spelling | Where |
|---|---|
| **"iWAPDA Bills"** | Header (`_SiteHeader.cshtml:19`), footer (`_SiteFooter.cshtml:11,55`), login (`Admin/Login.cshtml:15`), `_Layout.cshtml:6,19` fallback title |
| **"WAPDA Bills"** | Every `<title>` (`SetMeta` appends "\| WAPDA Bills", `SeoPagesController.cs:271–276`; `HomeController.cs:12`; `BlogController.cs:19`; `JobsController.cs:19`), all legal copy (`LegalContent.cs`), `SeoFilter` fallback (`SeoFilter.cs:92–100`) |

And three taglines: header "Pakistan electricity lookup", footer "Free public utility helper for DISCO duplicate bills", login "Admin desk". Whichever spelling wins, it should become **one setting** (`brand.name`) consumed by header, footer, titles and legal copy — today it is 20+ literals in 8 files.

## 5. Admin auth — how it works (no credential values in this note)

- Cookie auth (`Program.cs`): cookie name `wapda.admin`, `LoginPath = /admin/login`. `AdminController` is `[Authorize]` (`AdminController.cs:13`); the login GET/POST are the only anonymous actions.
- Login POST (`AdminController.cs:53–58`) compares `IConfiguration["Admin:Username"]` and `IConfiguration["Admin:Password"]` with ordinal (case-sensitive) string equality and rejects an empty password.
- **No seeded credentials exist anywhere.** `ContentSeeder` seeds no admin user, no password hash, no role. There is no `appsettings.Development.json` in the repo.
- **Shipped config makes login impossible:** `appsettings.json` ships `Admin:Password` **empty** (verified present-but-empty; `Admin:Username` is set). The local instance was started with only `ASPNETCORE_ENVIRONMENT=Development` and no `Admin:*` environment variables. Consequence: the signed-in admin screens could **not** be rendered or verified locally; only `/admin/login` was captured. For the editable phase, local verification will need a real `Admin:Password` supplied via environment variable (never committed), and the phase should add: a password hash instead of plaintext config comparison, a change-password screen, and (if more than one person will edit copy) roles or at least a second account.
- Single shared credential; no hashing; no lockout; no change-password UI.

## 6. Dead / orphaned views (relevant to the editable phase — do not seed these)

- `Views/Shared/_ServiceSections.cshtml` (60 lines: find-number steps, resources, FAQs, offices) — **referenced nowhere**. Its headings are not rendered; do not migrate them into the copy model unless the partial is revived.
- `Views/SeoPages/_LegalChrome.cshtml` — **referenced nowhere**; legal pages use `_LegalHeader` + `_LegalNav` + `_LegalSections`.
- `Views/Home/Privacy.cshtml` — **orphaned** (no `HomeController.Privacy` action, no route); still contains the ASP.NET template placeholder "Use this page to detail your site's privacy policy."
- `Views/Shared/_Layout.cshtml.css` — untouched ASP.NET template stylesheet, never loaded.

## 7. Counts and recommendation

### Counts

| | Groups | Rows in this note | Strings (approx.) |
|---|---|---|---|
| **Editable today (List A)** | 3 screens | 5 (A1–A5) | 24 fields (3 SEO + 9 guide + 12 career) |
| **Hardcoded (List B)** | 10 groups (B1–B10) | **130 rows** | **~370 discrete strings** |

Breakdown of the ~370: B1 brand/shell 16 rows (~30 strings); B2 home hero/checker 22 rows (~45); B3 home sections 15 rows (~35); B4 FAQ/resources 4 rows / 33 items; B5 DISCO/region/nav 10 rows / ~150 data points; B6 legal 8 rows / 25 sections; B7 controller meta 13 rows / ~45 strings; B8 bill flow 10 rows / ~25 strings; B9 remaining views 19 rows / ~60 strings; B10 admin UI 5 rows / ~25 strings. Row counts are exact to the tables above; string counts are the working tally — grouping choices move the number by ±20, not by an order of magnitude. The honest ratio is **~24 editable fields vs ~370 hardcoded strings (≈ 6% editable)**.

### Recommendation for the "make everything editable" phase

1. **Do not extend `SiteSetting`** (§1). Build a new grouped key-value model (`Group` + `Key` + `Value`, e.g. `brand`, `home.hero`, `home.how`, `home.charges`, `faq`, `legal`, `bill`, `contact`, `seo.meta`, `nav`, `footer`), seeded verbatim from the tables in §3, consumed directly by views (not as a fallback — see the A1 finding).
2. **Seed order (highest value first):** (a) brand + footer + contact emails (B1, B9.6–B9.8 — includes the live placeholder data); (b) home hero + checker + sections (B2–B3 — the page the redesign touches first); (c) FAQ + charges + resources (B4, B3.12); (d) DISCO/region display fields (B5 — display fields only; codes/slugs stay in code); (e) controller meta (B7 — replace `SetMeta` literals with per-page editable fields); (f) bill-flow + error copy (B8); (g) legal (B6 — with a review/confirm step); (h) admin UI copy (B10 — last).
3. **Fix the A1 bug as part of it:** either wire the SEO settings into views directly or delete the screen — an admin screen that changes nothing is worse than no screen.
4. **Add the missing admin surfaces:** a contact-message inbox (A4 — messages are currently write-only) and a change-password screen (§5).
5. **Settle the brand spelling first** (§4) — it is 20+ literals in 8 files and every seed value depends on it.
6. **Do not seed the dead views** (§6) — `_ServiceSections`, `_LegalChrome`, `Home/Privacy.cshtml` — until/unless they are revived.
