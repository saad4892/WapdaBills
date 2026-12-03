# WapdaBills — Redesign Analysis (2026-12-04, head b01f089)

## What the site is
ASP.NET Core MVC (.NET 9.0), SQLite, Razor views, custom CSS only.
Pakistan electricity duplicate-bill checker. User picks a DISCO, enters a
14-digit reference number (or 8–10 digit consumer/customer ID) with a U/R
code; `PitcBillService` fetches the live bill from the PITC portal and the
result page shows a summary + the official bill document in an iframe.
K-Electric (Karachi) is NOT on PITC — it gets its own explainer page with
an external link to ke.com.pk. Brand name in UI after redesign: **iWAPDA Bills**.

## Stack facts
- `WapdaBill.csproj`: net9.0, EF Core Sqlite 9.0.10 only.
- `wwwroot/lib/` has bootstrap + jquery + jquery-validation files, but
  `_Layout.cshtml` does NOT load any of them. Only `~/css/site.css`,
  `~/js/nav.js`, `~/js/site.js` are loaded. Google Font: Plus Jakarta Sans
  (400/500/600/700/800) only.
- `wwwroot/css/site.css` is 1527 lines; current palette is ink navy
  `#122033` + green accent `#0f6e56` on `#f3f6f8`. Views use many classes
  defined there.
- JS hooks that MUST survive any markup change (site.js / nav.js):
  `#bill-form`, `#Region`, `#Company`, `#SearchBy`, `#Number`,
  `#ru-row`, `#ke-note`, `#pitc-fields`, `#pitc-meta`, `#open-bill`,
  `#ref-help-modal`, `#ref-help-open/close/dismiss`, `.bill-tool__grid`
  (alert insert point), `.alert` (created by JS), `#site-header`,
  `#nav-toggle`, `#mobile-drawer`, `#drawer-backdrop`, `#drawer-close`,
  `[data-nav-item]`, `.nav-trigger`, `.nav-panel`, `.is-open`,
  `.is-scrolled`, `[data-accordion]`, `.mobile-accordion__trigger/panel`,
  `[data-footer-col]`, `.footer-col__trigger/panel`, `#back-to-top`.
- `site.js` behaviour: company select toggles PITC fields vs KE note and
  submit label ("Check Bill" / "Open K-Electric"); digit-count auto-switch
  refno/appno ( <14 digits → appno, hides U/R row); client validation
  (company required; PITC needs ≥14 or ≥8 digits) with inline `.alert`;
  submit disables button + "Checking bill..."; ref-help `<dialog>` modal;
  `/?company=&region=` deep-links + scroll to `#bill-form`.
- `nav.js` behaviour: desktop dropdown/mega menus (hover + click + arrows),
  mobile drawer with focus trap, footer accordions on mobile, back-to-top,
  header `is-scrolled` shadow.

## Routes (all must keep working; SEO URLs unchanged)
- `/` Home/Index (LookupForm) — bill checker form POSTs to `Bill/Open`
  (fields: `Region` hidden, `SearchBy` hidden, `Company` select,
  `Number` input, `Ru` radios U/`` and R, anti-forgery token). On success
  redirects to `Bill/Result?company&number&by&ru`. Errors re-render Index
  with `Model.Error` in `.alert`.
- `/bill/result` (GET) — `BillFetchResult` model: Company, Number,
  SearchBy, RuUsed, Summary{Name, Reference, ConsumerId, BillMonth,
  DueDate, PayableWithin, PayableAfter, Units}, DisplayHtml. Iframe
  `src` = `Bill/Document` (same params); `window.message` from the
  document resizes the iframe; Print button prints iframe content.
- `/bill/ke` (non-PITC company) — `DiscoCompany` model: Note,
  ExternalUrl. `/bill/missing` — `ViewData["Message"]`.
- POST `/api/snaps` — PITC snaps proxy (JSON REF_NO/BILL_MONTH). No UI.
- DISCO landings (SeoPagesController): `/lesco-bill`, `/mepco-bill`,
  `/iesco-bill`, `/fesco-bill`, `/gepco-bill`, `/pesco-bill`,
  `/hazeco-bill`, `/tesco-bill`, `/kelectric-bill`, `/hesco-bill`,
  `/sepco-bill`, `/qesco-bill`, `/ajked-bill` → Disco.cshtml
  (ViewData NavLink, Company, CheckerUrl).
- Region hubs: `/punjab-electricity-bills`, `/sindh-electricity-bills`,
  `/kpk-electricity-bills`, `/balochistan-electricity-bills`,
  `/kashmir-gb-electricity-bills` → Region.cshtml (NavLink, Hub,
  Companies[], Cities[], CheckerUrl, RelatedRegions[]).
- Tools/guides: `/bill-calculator`, `/peak-hours-guide`,
  `/unit-rates-tariff` (Tool.cshtml, Heading+Body), `/how-to-check-bill`,
  `/online-bill-payment`, `/complaint-helpline` (Guide.cshtml,
  Heading+Steps[]).
- Legal: `/about-us` (+`/about`), `/privacy-policy` (+`/privacy`),
  `/terms-and-conditions` (+`/terms`), `/disclaimer`, `/contact-us`
  (+`/contact`; POST /contact-us with ContactFormModel Name/Email/Message
  + honeypot `Website`, anti-forgery, validation spans, sent state via
  ViewData["ContactSent"], emails via ViewData PublicEmail/PrivacyEmail).
  Legal pages use `_LegalHeader` + `_LegalSections` (LegalContent) +
  `_LegalNav` (SiteNav.LegalLinks). `_LegalChrome` partial exists but is
  not referenced by any view (dead partial — keep, restyle harmlessly).
- `/guides` + `/guides/{slug}` (Blog), `/faqs`, `/find-number`,
  `/resources`, `/offices` (InfoController), `/careers` +
  `/careers/{id:int}` (JobsController).
- Admin (cookie auth, `/admin` noindex): `/admin` (Index, ViewBag.Guides
  /Jobs counts), `/admin/login` (POST username/password + returnUrl,
  ViewData Error), `/admin/logout` (POST), `/admin/guides`,
  `/admin/guides/edit/{id?}` (POST multipart: BlogPost fields Id,
  ImagePath hidden, Title, Slug, Excerpt, Body, MetaDescription,
  MetaKeywords, cover file, removeImage checkbox, IsPublished;
  validation summary), `/admin/guides/delete/{id}` (POST),
  `/admin/careers`, `/admin/careers/edit/{id?}` (same pattern + JobListing
  fields Organization, Location, EmploymentType, Summary, ApplyUrl,
  Deadline date), `/admin/careers/delete/{id}`, `/admin/seo` (GET/POST
  SiteSetting: SiteTitle, MetaDescription, MetaKeywords; TempData Saved).
- `/sitemap.xml`, `/robots.txt`, `/Home/Error` (ErrorViewModel).
- `Views/Home/Privacy.cshtml` is a leftover default template ("Use this
  page to detail your site's privacy policy.") — no route renders it
  (privacy is served by SeoPages). Restyle only if trivial; it is dead.
- Shared: `_Layout` (meta/canonical/OG/robots from ViewData Title,
  Description, Keywords; admin noindex; admin strip when authenticated;
  header/footer partials; nav.js + site.js), `_SiteHeader` (brand,
  PrimaryMenus mega/dropdowns, mobile drawer), `_SiteFooter` (brand
  block, mission, disclaimer, FooterColumns, meta links, back-to-top),
  `_ServiceSections` (find-number steps, resources, FAQs, offices —
  used by which pages? check callers), `_ValidationScriptsPartial`
  (exists; check whether any view loads it — jQuery validation is NOT
  loaded by _Layout, so validation spans are server-rendered only),
  `Components/LatestContent/Default` (Guides + Careers blocks on home),
  `Error.cshtml` (default template text — needs a full redesign too).

## DISCOs (DiscoCatalog.All, 12) — real data, use `company.Color`
LESCO #c45c26 Lahore; GEPCO #1f7a4d Gujranwala; FESCO #b45309
Faisalabad; IESCO #1d4e89 Islamabad; MEPCO #9f1239 Multan;
HAZECO #0369a1 Abbottabad; PESCO #0f766e Peshawar; TESCO #6d28d9
tribal districts; HESCO #b45309 Hyderabad; SEPCO #0e7490 Sukkur;
K-Electric #15803d Karachi (UsesPitc=false); QESCO #a16207 Quetta.
Regions: Punjab, Islamabad, Khyber Pakhtunkhwa, Sindh, Balochistan.
AJKED is a 13th landing with no catalog entry (no PITC).

## Content sources (do not change)
- `SiteContent`: Resources (8), Faqs (8), HomeFaqs (5), Headquarters().
- `LegalContent`, `RegionalHubContent`, `ContentSeeder` (seeded guides/jobs).
- Home FAQ JSON-LD in Index.cshtml — keep the script block exactly.

## Redesign constraints (from the brief)
- Frontend only: Views + wwwroot/css + wwwroot/js. NEVER touch
  Controllers/, Services/, Models/, Data/, Program.cs, appsettings.
- Keep every form's action/method/field names, every URL, meta/canonical
  logic, JSON-LD, and all JS hooks listed above.
- No new dependencies. Plus Jakarta Sans stays; no extra font family.
- Reusable tokens (CSS custom properties) + shared partials.
- Fully responsive; loading/validation/empty/error states kept and
  improved visually.
