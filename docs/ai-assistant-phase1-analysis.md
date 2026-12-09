# AI Electricity Bill Assistant — Phase 1 Analysis (read-only)

Date: 2026-12-09. Repo: `~/workspace/wapda-bills/` (ASP.NET Core MVC, .NET 9, SQLite,
single `Microsoft.EntityFrameworkCore.Sqlite` package). No code was changed for this
analysis. Scope: map the existing bill lookup end to end and the exact plug-in points
for the assistant, so Phases 2–6 reuse the lookup without breaking it.

---

## (a) Bill-check flow, end to end

```
Homepage / DISCO landing
  └─ Views/Shared/_BillChecker.cshtml        (2-field form: DISCO + 14-digit ref)
       POST /Bill/Open  (LookupForm: Company, Region, SearchBy="refno", Number, Ru)
         └─ Controllers/BillController.cs:25  Open()
              ├─ DiscoCatalog.Find(form.Company)            → unknown code: error back to home
              ├─ company.UsesPitc == false (K-Electric)     → Views/Bill/Ke.cshtml guidance
              ├─ PitcBillService.TryNormalize(...)          → 14-digit check / R-U handling
              ├─ PitcBillService.GetAsync(company, number, searchBy, ru)
              │    └─ Services/PitcBillService.cs:37
              └─ success → 302 to /Bill/Result?company=&number=&by=&ru=
                   failure → home view re-rendered with form.Error

GET /Bill/Result  (BillController.cs:92)
  └─ re-validates + re-fetches via the SAME GetAsync() (no separate path)
  └─ Views/Bill/Result.cshtml
       ├─ summary pay panel + stats grid (from BillFetchResult.Summary)
       └─ <iframe src="/Bill/Document?...">  (BillController.cs:140)
            └─ returns result.DisplayHtml (the PITC bill page, re-based + fitted)

GET /Bill/Document  (BillController.cs:140)
  └─ GetAsync() again → Content(result.DisplayHtml, "text/html")

POST /api/snaps  (BillController.cs:171, [IgnoreAntiforgeryToken])
  └─ Proxies the PITC bill-download call (usersnap.pitc.com.pk).
     Body cap 400 chars; REF_NO 10–16 chars; BILL_MONTH 6–20 chars.
     The DisplayHtml hook rewrites the iframe's fetch/XHR for that host to /api/snaps.
```

### Inside `PitcBillService` (`Services/PitcBillService.cs`)

- **Singleton** (`Program.cs:29`), `IMemoryCache` 15-minute cache (`CacheFor`, line 14).
  `GetAsync()` (line 37) returns a cached **successful** result for key
  `{Company.Code}|{searchBy}|{number}|{ru}`; failures are never cached.
- `FetchFreshAsync()` (line ~62): fails fast with an honest message when the CAPTCHA
  solver is unavailable. Retries the whole fetch **only when the failure was a
  CAPTCHA error**, up to `Captcha:MaxAttempts` (default 3, clamped 1–5, line 26).
  A non-CAPTCHA, non-bill response stops the loop immediately (number/company wrong).
- `AttemptFetchAsync()` (~line 140): one pass = main search, plus the two existing
  fallbacks — (1) `appno` mode re-posts with the search-by radio postback,
  (2) `refno` with empty `ru` retries with `ru = "R"`. The final `RuUsed` is
  returned so the result page shows the working U/R code.
- `RequestBillAsync()` (~line 176): **per-fetch `new HttpClient`** with its own
  `CookieContainer` (the CAPTCHA image is session-bound), 40 s timeout, Chrome
  user-agent. `GET https://bill.pitc.com.pk/{company.Slug}` → solve CAPTCHA →
  `POST` the form (all hidden inputs scraped from the page, `__VIEWSTATE` required,
  `searchTextBox` = number, `ruCodeTextBox` = ru, `btnSearch` = Search).
- `SolveCaptchaAsync()` (~line 247): downloads `id="captchaImage"` with the **same**
  client/cookies, OCR via `ICaptchaSolver` (segmented Tesseract, 6 chars A–Z0–9).
- `IsBill()` (line 356): HTML contains `payable-card-amount` **and** the number.
- `ParseSummary()` (line 360): regex-scrapes the 8 summary fields (see table below).
- `PrepareForDisplay()` (line 381): re-bases relative href/src/action to
  `https://bill.pitc.com.pk`, injects viewport meta + fit/resize/height-report
  script + the `/api/snaps` fetch/XHR rewrite.
- `TryNormalize()` (line 567, **public static — directly reusable**): strips
  whitespace, upper-cases, takes digits, consumes a trailing `U`/`R` letter.
  `refno` must be **exactly 14 digits**; `appno` (customer ID) **8–14 digits**;
  `Ru` is `"R"` when the trailing letter or the `Ru` param is R, else `""`.
  Error strings are user-facing and reusable verbatim.

### DISCO catalogue (`Services/DiscoCatalog.cs`)

- 12 companies. **11 use PITC** (`Slug` set → `UsesPitc`, line 29): LESCO, GEPCO,
  FESCO, IESCO, MEPCO, HAZECO, PESCO, TESCO, HESCO, SEPCO, QESCO. Slugs are
  `lescobill`, `gepcobill`, `fescobill`, `iescobill`, `mepcobill`, `hazecobill`,
  `pescobill`, `tescobill`, `hescobill`, `sepcobill`, `qescobill`.
- **K-Electric (`ke`) has no `Slug`** → `UsesPitc == false`. It can never be fetched
  from PITC; the app shows the `Ke` guidance view and links `https://ke.com.pk/bills-e-payments/`
  (13-digit account number, KE Live, SMS 8119). The checker form still lists KE and
  shows the KE note client-side (`_BillChecker.cshtml`, `#ke-note`).
- **AJKED is NOT in the catalogue** — no AJKED lookup exists in the app, even though
  PITC serves AJK bills. The assistant must not claim AJKED works.
- 5 regions (`Punjab`, `Islamabad`, `Khyber Pakhtunkhwa`, `Sindh`, `Balochistan`).
  `Region` is derived from the selected company (first region) and posted as a
  hidden field; the checker UI no longer asks for it.

### Form contract (do not change)

`Views/Shared/_BillChecker.cshtml` posts `Company`, `Region`, `SearchBy`, `Number`,
`Ru` to `BillController.Open` with `[ValidateAntiForgeryToken]`. The visible
company picker is a custom dropdown synced to a visually-hidden native `<select>`
by `wwwroot/js/bill-checker.js`. On valid submit it shows the loader overlay and
does a **normal form POST (not fetch)**. Field names are called out in the view
header as the controller's binding and "must not change".

---

## (b) Exact bill-field table

Source of truth: `Models/BillSummary.cs` (8 string properties, `""` when missing) +
`PitcBillService.ParseSummary()` (`PitcBillService.cs:360`). `Models/BillFetchResult.cs`
adds `Success`, `Error`, `DisplayHtml` (full PITC bill HTML), `RuUsed`, `Number`,
`SearchBy`, `Company`, `CacheKey`. The assistant card may only show fields from this
table; empty strings must be hidden, never rendered as data.

| Field (BillSummary) | PITC source (regex in ParseSummary) | Present? |
|---|---|---|
| `Name` (consumer name) | `val-space--address` span | Conditional — `""` when the pattern misses. Note: sourced from the bill's address block, not a dedicated name field |
| `Reference` | `val-space--ref-no` | Conditional — `""` when missing; result view falls back to the submitted `Number` |
| `ConsumerId` | text after `CONSUMER ID` label | Conditional — `""` when missing |
| `BillMonth` | `data-bill-month="…"` attribute | Conditional — `""` when missing |
| `DueDate` | `right-main-val--due` | Conditional — `""` when missing |
| `PayableWithin` | `payable-card-amount` | Present when a bill is found (it is also the `IsBill` signal) |
| `PayableAfter` | `lp-surcharge-bottom-val` | Conditional — `""` when missing |
| `Units` | value after the `UNITS` label | Conditional — `""` when missing |

**Fields that do NOT exist anywhere in the backend — never show or invent them:**

- Bill issue date, previous balance / arrears, **late-payment surcharge amount**
  (`PayableAfter` is the *total payable after the due date*, not the surcharge —
  never label it "surcharge"), payment status (paid/unpaid — PITC returns no such
  field), meter reading, tariff slab, bill history / previous months, PDF download.
- "Download bill" in the current app = the `Document` iframe + the result page's
  Print button (`Result.cshtml`, `#print-bill` → `frame.contentWindow.print()`),
  plus the PITC download inside the iframe via `/api/snaps`. The assistant's
  "View full bill / Download" actions must link to the existing
  `/Bill/Result?company=&number=&by=&ru=` page — do not build a new download path.
- "Pichlay month ka bill kitna tha?" cannot be answered: there is no history
  endpoint and bill lookups are not stored (see §c). The assistant must say so
  and offer the current bill.

---

## (c) Session / state findings

- **No ASP.NET session.** No `AddSession`/`UseSession` anywhere (`Program.cs` has
  none). There is no server-side per-user state to reuse.
- `TempData` is used only in `AdminController` (e.g. `TempData["Saved"]`,
  `AdminController.cs:144,197,542`) — cookie-based TempData, admin-only, irrelevant.
- Auth is cookie-based **for `/admin` only** (`Program.cs:18-26`, cookie
  `wapda.admin`, `HttpOnly`, login path `/admin/login`). Public users are anonymous;
  the assistant must not require login.
- **What survives across requests today:** (1) `IMemoryCache` — the 15-min bill
  cache (in-process, single server); (2) browser `localStorage` —
  `iwapda-lang` (`en`|`ur`, `wwwroot/js/i18n.js`) and `iwapda.recent` (last 6
  searches, `wwwroot/js/bill-checker.js:52,363`); (3) the bill itself is re-fetched
  on every `Result`/`Document` hit (cache aside); (4) nothing is written to the
  DB by a bill lookup.
- **Recommended conversation state (Phase 4):** server-side `IMemoryCache` keyed by
  a random conversation id (Guid) issued on first contact and kept client-side
  (cookie `wapda.assistant`, or returned in the first chat JSON and stored in
  `localStorage` — either is fine; do **not** reuse the `wapda.admin` cookie).
  Sliding expiry ~30 min; store only: language, DISCO code, normalized number,
  `searchBy`, `ru`, last `BillSummary`, turn count, last Gemini model used; cap
  stored turns (last ~10 exchanges). Never store `DisplayHtml` in conversation
  state. Cache loss on app restart is acceptable — the UI must treat a stale id
  as "start a new conversation", not an error.

---

## (d) Layout / frontend integration points

- `_Layout.cshtml` structure: pre-paint language script → Tailwind Play CDN
  (preflight **off**) → `~/css/site.css` (`asp-append-version`) → optional
  admin strip → `@await Html.PartialAsync("_SiteHeader")` (line 96) →
  `<main id="main">@RenderBody()</main>` (lines 98-100) →
  `@await Html.PartialAsync("_SiteFooter")` (line 102) →
  `@await Html.PartialAsync("_MobileTabBar")` (line 104) → scripts
  `i18n.js`, `nav.js`, `site.js`, `bill-checker.js` (lines 106-109) →
  `@RenderSectionAsync("Scripts", required: false)` (line 110).
- **Floating launcher:** new partial (e.g. `Views/Shared/_AssistantLauncher.cshtml`)
  rendered in `_Layout` after `_MobileTabBar` — one place, every page, no per-page
  edits. It must float **above** the mobile tab bar (`<1024px`) and never cover
  the Bills tab or the checker submit button (z-index + bottom offset; verify at
  390px width).
- **Dedicated page:** new `AssistantController` + `Views/Assistant/Index.cshtml`.
  Default route `{controller=Home}/{action=Index}/{id?}` (`Program.cs`) gives
  `/assistant` automatically. `CanonicalRedirectMiddleware`
  (`Services/SiteUrl.cs:42`) lower-cases paths and strips trailing slashes on GET,
  but **exempts `/api/`** — so `/api/assistant/chat` POSTs are never redirected.
  Set `ViewData["Robots"] = "noindex, nofollow"` on the assistant page (thin chat
  content; bill results are already noindex — `BillController.cs:96-99, Result`
  and `Document` set `Cache-Control: no-store`).
- **Nav:** `SiteNav.PrimaryMenus` (`Services/SiteNav.cs:73`) = DISCOs, By Region,
  tools (mega), guides. The header + mobile drawer render these automatically, so
  adding the assistant there is one list entry. The mobile tab bar
  (`_MobileTabBar.cshtml`) has exactly 3 tabs (Home / Bills / History) — do not
  add a 4th; the floating launcher is the mobile entry point.
- **Frontend conventions:** vanilla JS, no framework (4 small files, 6,052 lines
  total). `i18n.js`: Urdu-only dictionary, `[data-i18n]` attributes, English is
  captured live from server-rendered text, `localStorage` key `iwapda-lang`.
  Chat chrome labels should follow the same `data-i18n` pattern; chat *content*
  is server-generated per turn (language detected server-side, §g).
  `bill-checker.js`: normal POST + loader overlay — the assistant chat itself
  should use `fetch` JSON (new `wwwroot/js/assistant.js`), not a form POST.
  Static files: `UseStaticFiles()` + `MapStaticAssets()`; images under
  `wwwroot/img/` (`discos/`, `tools/`, `hero-illustration.png`, `loader-bolt.gif`).
- **Theme tokens** (`wwwroot/css/site.css:22-62`, 4,461 lines): `--primary: #159a12`,
  `--primary-hover: #0f8a0e`, `--primary-light: #dff3dc`, `--accent: #18a018`,
  `--bg-body: #eef8ee`, `--bg-surface: #ffffff`, `--text-main: #0b2239`,
  `--text-muted: #2c4257`, `--due-bg: #fef3c7` / `--due-text: #92400e` (the only
  amber — due-date highlight), `--blue: #159a12` (legacy alias: the "one accent"
  is green, not blue). Fonts: Inter (400–800) + Noto Nastaliq Urdu. Brand bolt
  SVG path (favicon + header mark): `M37 8 L17 35 H28 L24 56 L47 28 H36 Z`.
  Assistant styling belongs in `site.css`, not Tailwind-only classes (the
  Tailwind Play CDN is a runtime dependency; classes vanish offline).
- **Character:** build from the brand bolt as inline SVG/CSS animation (blink,
  bob, wave, thinking dots) — no emoji robot (spec §9), no new image dependency
  required. The loader already proves the pattern (`loader-bolt.gif`).

---

## (e) Config / secret pattern (for the future Gemini key)

- `appsettings.json` sections: `Seo`, `Captcha` (`TesseractPath`, `MaxAttempts`,
  `TimeoutSeconds`), `ConnectionStrings`, `Admin` (`Username: "admin"`,
  `Password: ""`), `Contact`. It is committed to GitHub — **never put a real key
  in it**.
- Secrets come from the environment: the admin password is read as
  `_config["Admin:Username"]` / `_config["Admin:Password"]`
  (`AdminController.cs:260-261`) and set on the VPS via env vars in
  `/etc/wapdabill/wapdabill.env` (systemd env file). The same pattern is used for
  the launch switch `Seo__AllowSearchIndexing`.
- **Gemini key pattern (Phase 3):** new `Gemini` section in `appsettings.json`
  with empty placeholders (`ApiKey: ""`, `Models: [...]`), read via
  `IConfiguration` in the provider service only, real value supplied as env var
  `Gemini__ApiKey` on the VPS. The key must never appear in a view, in JS, in a
  log line, or in the repo. If `Gemini:ApiKey` is empty, the assistant must still
  work in guided (no-LLM) mode — bill lookup never depends on it.

---

## (f) Rate limiting / abuse protection: NONE (except inherent throttles)

- No `AddRateLimiter` / `UseRateLimiter`, no per-IP logic, no middleware, no
  attributes anywhere in the app. Grep for `ratelimit|throttl` returns nothing.
- Inherent throttles only: 15-min `IMemoryCache` dedupe of identical successful
  lookups; CAPTCHA max 3 attempts per fetch; Tesseract 15 s timeout; PITC
  `HttpClient` 40 s timeout; `/api/snaps` 400-char body cap + field-length checks.
- **The assistant must add its own limits (Phase 3/4):** per-IP chat turns
  (e.g. 20/min), per-IP + per-conversation bill lookups (e.g. 10/hour/IP,
  5/conversation), request-body cap, Gemini daily cap. The 15-min bill cache
  already bounds PITC cost for repeat lookups — reuse it, do not add a second
  cache. Bill lookup must stay callable when Gemini is down or over quota.

---

## (g) Recommended architecture

No new frameworks, no new NuGet packages (only EF Core Sqlite is referenced;
everything below uses in-box .NET: `HttpClient`, `System.Text.Json`,
`IMemoryCache`, cookie/`localStorage` state).

```
Browser (/assistant page + floating launcher, wwwroot/js/assistant.js)
  │  POST /api/assistant/chat  { conversationId?, message, lang? }  (JSON, fetch)
  ▼
AssistantController (new, /api/assistant/chat; GET /assistant page)
  │  validates body size, applies per-IP / per-conversation rate limits,
  │  loads or creates conversation state from IMemoryCache
  ▼
AssistantConversationService (new, scoped) — the turn loop, in this order:
  │  1. Deterministic slot handling FIRST (no Gemini call):
  │     - DISCO match against DiscoCatalog (name/code/alias, EN + UR)
  │     - reference extraction + PitcBillService.TryNormalize()
  │     - KE branch → KE guidance (ke.com.pk), never a PITC fetch
  │     - "where is my reference number" → /how-to-check-bill guidance
  │     - quick-action intents (Check My Bill / Due Date / Understand / Download)
  │  2. Gemini ONLY for free-text understanding + conversational explanation
  │  3. Bill lookup via PitcBillService.GetAsync() — the ONLY lookup path
  │  4. Bill-card DTO built from BillSummary only (fields in §b)
  ▼
GeminiProvider (new, singleton) — HttpClient + System.Text.Json, REST
generateContent, key from IConfiguration["Gemini:ApiKey"] (env only).
Fallback chain (REQUIRED, exact priority order, Saad 2026-12-09):
  1. gemini-3.8-flash
  2. gemini-3.6-flash
  3. gemini-3.5-flash
  If a model returns no result (empty response, error, or quota failure),
  try the next model in sequence. Log which model answered each turn.
  NOTE: verify these exact model IDs against the Gemini API model list
  (listModels) in Phase 3 — the repo contains no Gemini reference to
  confirm them against, and versioned names must not be silently substituted.
  Timeout ~20–30 s per attempt; never send the reference number, the full
  DisplayHtml, or any other personal data to Gemini — it receives only the
  structured BillSummary fields needed to explain a result, plus the user's
  question. If all three models fail, degrade to the guided flow + templated
  explanation (bill lookup still works).
  ▼
PitcBillService.GetAsync() (existing, unchanged) → BillFetchResult
```

- **Conversation state:** `IMemoryCache`, key = conversation id, sliding expiry
  ~30 min (§c). Stores language, DISCO code, normalized number, `searchBy`, `ru`,
  last `BillSummary`, turn count, last model used. The service never asks for a
  value it already holds (DISCO/ref persist across turns).
- **Language:** detect per message — Urdu script → Urdu reply; Roman-Urdu
  markers / Latin-script Urdu → Roman Urdu reply; else English. The Gemini
  system prompt must carry the rule "answer in the user's language (English,
  Urdu, or Roman Urdu)". Chrome labels via the existing `data-i18n` dictionary.
- **Bill card:** server returns a JSON DTO with exactly the §b fields + company
  short/full name + U/R code + the existing `/Bill/Result?...` URL. The frontend
  renders the card (same field set and "Rs …" formatting as `Result.cshtml`),
  hides empty fields, highlights the due date with `--due-bg`/`--due-text`, and
  shows "View full bill" → the existing result page. A short conversational
  explanation is rendered below the card.
- **General questions** (tariffs, peak hours, surcharge rules, "bill zyada kyun
  aya"): answer from the existing site data first — `Services/TariffRates.cs`,
  the tools (`SiteNav.ToolLinks`, 10 calculators), guides — and link to them;
  Gemini supplies only general guidance, clearly separated from verified bill
  data. Never present a Gemini estimate as a bill amount.
- **Files to add (Phase 2–6):** `Controllers/AssistantController.cs`,
  `Services/AssistantConversationService.cs`, `Services/GeminiProvider.cs`,
  `Models/AssistantChatModels.cs` (request/response/card DTOs),
  `Views/Assistant/Index.cshtml`, `Views/Shared/_AssistantLauncher.cshtml`,
  `wwwroot/js/assistant.js`, `wwwroot/css/site.css` additions, `Gemini` section
  in `appsettings.json`. **Files not to touch:** `PitcBillService.cs`,
  `BillController.cs`, `DiscoCatalog.cs`, `_BillChecker.cshtml` (except nothing),
  `TryNormalize` — see §h.

---

## (h) Risks / gotchas — things that would break the existing checker

1. **Do not touch the lookup path.** `PitcBillService` request flow, `TryNormalize`,
   `DiscoCatalog` codes/slugs, `_BillChecker` field names, `BillController` routes.
   The checker is the site's core; the assistant is an additive layer on top.
2. **CAPTCHA cost.** Every fresh lookup costs 1–3 PITC round trips + Tesseract OCR
   (~10–20 s). Never let Gemini (or a retry loop) re-trigger lookups; one lookup
   per user confirmation, and rely on the 15-min cache for repeats.
3. **Never bypass validation.** The assistant must call `TryNormalize()` and
   `GetAsync()` — never call PITC directly, never accept a raw number from Gemini
   output as trusted input (re-validate everything the model echoes back).
4. **Reference numbers are personal data.** Never log them, never put them in a
   URL beyond the existing `/Bill/Result` pattern, never send them to Gemini,
   never render another user's bill. The chat API must validate exactly like the
   form does before any lookup.
5. **Empty fields are not data.** `BillSummary` strings are `""` when PITC's
   markup misses a pattern. Hide them; never render "—" as a value, never fill
   them from Gemini, never relabel `PayableAfter` as "surcharge", never claim a
   payment status.
6. **KE and AJKED.** KE must be routed to ke.com.pk guidance (no PITC fetch —
   `UsesPitc == false`); AJKED has no lookup at all. A wrong branch here is a
   visible, user-facing failure.
7. **Key handling.** Gemini key in VPS env only (`Gemini__ApiKey`). Any key in
   `appsettings.json`, a view, JS, or a log is a leak (the repo is pushed to
   GitHub after every deploy).
8. **Mobile overlap.** The floating launcher must not cover the bottom tab bar
   or the checker submit button at 390px; the chat panel must scroll correctly
   with the on-screen keyboard.
9. **No new dependencies.** Do not add the Google Generative AI SDK, SignalR, or
   a session package. Raw `HttpClient` + `System.Text.Json` (the repo's existing
   pattern: static client in `BillController.cs:11`, per-fetch client in
   `PitcBillService.cs:195-201`) is sufficient; `IHttpClientFactory` is in-box
   if a named client is preferred.
10. **Offline/CDN fragility.** Assistant CSS/JS must live in `site.css` /
    `wwwroot/js/assistant.js`; do not depend on the Tailwind Play CDN for
    anything the chat needs.
11. **RTL.** Urdu chat bubbles must mirror correctly (`dir="rtl"`, Noto Nastaliq
    Urdu is already loaded); test the EN→UR toggle inside the chat panel.
12. **In-process cache.** `IMemoryCache` conversations die on app restart — the
    client must handle a stale conversation id by starting fresh, not by erroring.
13. **Deploy rule.** After every live deploy, push to GitHub **after** live
    verification — and the Gemini key must exist in the VPS env file before the
    assistant goes live, or the LLM path stays disabled (guided mode only).
    The free Gemini key is currently the blocker (Saad to create at Google AI
    Studio; Secure Vault link sent 2026-12-09).
14. **Model names.** The 3.8 → 3.6 → 3.5 Flash chain is Saad's required order;
    confirm the exact API model IDs in Phase 3 before wiring them in.
