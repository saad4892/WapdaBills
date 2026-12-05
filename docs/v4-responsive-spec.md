# WapdaBills v4 — Responsive Redesign Spec (Desktop A + Mobile B)

**Status:** SPEC ONLY — read-only analysis. No repo file was modified except this file.
**Repo:** `~/workspace/wapda-bills`, `main` @ `98b8578` ("Bill-check errors: Roman Urdu messages to plain English").
**Live site:** https://wapda-bills.duckdns.org (ASP.NET Core, .NET 9).
**Prototype source:** `~/workspace/your_files/iwapda-bills-ui-prototypes/iwapda-bills-ui-prototypes.html` (759 lines, read in full — A and B in full, C skimmed).
**Approved direction (Saad, 2026-12-05 ~17:11 PKT):** DESKTOP = Direction A (Official Portal), MOBILE = Direction B (Mobile App style). One responsive site, switching at **1024px**. UI/CSS only. All functionality and all cards stay. EN/UR toggle, default English, Urdu = full RTL.

## 0. Decisions locked by this spec (read first)

| # | Decision |
|---|---|
| D1 | Breakpoint is **1024px**: `>= 1024px` renders Direction A, `< 1024px` renders Direction B. Single DOM, restyled by CSS media queries (see §6). No separate mobile templates, no device detection, no redirect. |
| D2 | **13 DISCOs, not 11, not 12.** The prototype covers 11 (A table/select and B chips omit HAZECO and AJKED). The live site has **13**: LESCO, MEPCO, FESCO, GEPCO, HESCO, IESCO, PESCO, QESCO, SEPCO, TESCO, HAZECO, AJKED, K-Electric. The implementation MUST cover all 13 everywhere the prototype shows companies (desktop table, mobile chips, desktop select). See **§8 / requirement R-13** — this is a deliberate deviation from the prototype, ordered by the parent. |
| D3 | Mobile checker MUST include a **K-Electric chip**. The prototype's mobile checker (standalone B, and the combined mobile view) lacks it. Do not replicate that gap. |
| D4 | Chips are rendered **from `DiscoCatalog.All`** (server-side Razor loop) so they stay in sync with the catalog — never a hardcoded chip list in markup or JS. AJKED is the one exception: it is NOT in `DiscoCatalog.All` (see §8.2) and is rendered as a 13th chip from `SiteNav` / existing Content keys. |
| D5 | Admin-managed copy (512 keys in `Services/ContentDefaults.cs`, groups `brand/home/sections/faqs/providers/regions/tools/guides/legal/bill/contact`) keeps working untouched. The new UI reads the **same Content keys**, never hardcodes admin-managed copy. The EN/UR toggle translates **chrome strings only** (see §7); admin content renders as stored (English). |
| D6 | No backend change: no controller, service, route, ViewModel, binding, or DB change. The checker POST still binds to `LookupForm` (`BillController.Open`) with field names `Company`, `Region`, `SearchBy`, `Number`, `Ru` — these names MUST NOT change. |
| D7 | Fonts: **Public Sans** (A), **Nunito** (B), **Noto Nastaliq Urdu** (Urdu mode). They replace the current Plus Jakarta Sans + Inter. |

---

## 1. Direction A — exact tokens & structure (desktop, ≥1024px)

Source: `.pa*` rules in the prototype. All values verified by reading the file (grep counts: `#01411c` ×24).

### 1.1 Tokens

| Token | Value | Where |
|---|---|---|
| Pakistan green (primary) | `#01411c` | Topbar, nav bottom border (3px), box heads, submit button, table header text, footer bg, focus outline |
| Pakistan green, hover/darker | `#012d13` | Submit hover |
| Page background | `#ffffff` | Whole A surface |
| Ink | `#1b1b1b` | Body text (NOT `#141414` — that is Direction C's ink) |
| Muted text | `#5a5a5a` | Hints, secondary text |
| Table header bg | `#e9f2ea` | `<thead> th` |
| Table cell border | `#c9d4cb` | `th, td` |
| Box border | `#8a9a8e` | `.pa-box` |
| Notice bg | `#f2f7f2` | `.pa-notice`, border `#01411c` |
| Input border | `#767676` | Text inputs + selects |
| Nav divider | `#d5d5d5` | Between nav links |
| Flag strip | 6px high: 25% `#e8e8e8` + 75% `#01411c` | Very top of page (`.pa-flag`) |
| Brand small (tagline) | `#cfe3d4` | On green topbar |
| Box-head tag | `#9fc4a9` border / `#d9ecdd` text | "Sample bill" pill on green head |
| Footer text | `#d9ecdd` on `#01411c` | |
| Error text | `#b3261e` | Shared `.err` (all prototypes) |
| Corner radius | **0 everywhere** | Square corners — boxes, inputs, buttons, toggle |
| Font | **Public Sans** 400/500/600/700/800, fallback Arial, sans-serif | |

### 1.2 Structure (top to bottom)

1. **Flag strip** — 6px, grey + green (decorative, `aria-hidden`).
2. **Topbar** (`.pa-topbar`, bg `#01411c`, padding `14px 18px`, flex space-between):
   - Brand left: white square mark 42×42 (green lightning bolt SVG — same bolt path as live site, recolored; **no amber**), brand name 19px/800, tagline 12px `#cfe3d4`.
   - **EN/UR toggle right** (`.lang-toggle`, square corners in A, border white, `button.on` = white bg + `#01411c` text, 13px/700, padding `6px 13px`, min-height 36px).
3. **Nav bar** (`.pa-nav`, white bg, `border-bottom: 3px solid #01411c`, flex-wrap):
   - Links: `#01411c`, 13.5px/700, UPPERCASE, letter-spacing `.03em`, padding `11px 16px`, `border-right: 1px solid #d5d5d5`, min-height 44px.
   - First link (Home) is inverted: bg `#01411c`, white text.
   - **Live mapping problem — see §6.3:** the live nav is NOT 4 flat links; it is Home + 4 dropdown/mega menus (DISCOs, By Region, Calculators & Utilities, Guides & Support) + gold CTA. The A bar restyles these menus; it does not delete them. The prototype's 4 links (Home / Check Bill / Companies / Help) are a simplification.
4. **Inner container** (`.pa-inner`, max-width **1020px**, centered, padding `18px 16px 8px`).
5. **Notice box** (`.pa-notice`, border `#01411c`, bg `#f2f7f2`, padding `12px 14px`, 14px/1.55): bold `NOTICE` label (`white-space: nowrap`, `#01411c`) + one sentence.
6. **Grid** (`.pa-grid`): 1 column below 860px; **`5fr 7fr` at ≥860px** — checker box left, companies table right.
7. **Checker box** (`.pa-box`): green box-head (15px/700, padding `10px 14px`) + body (padding `16px 14px 18px`):
   - Field label 13.5px/700, margin-bottom 6px; optional marker `.opt` 400 `#5a5a5a`.
   - Inputs/selects: width 100%, border `1px #767676`, radius 0, 16px, padding `11px 12px`; focus = `outline: 2px solid #01411c`, border `#01411c`.
   - Hint 12.5px `#5a5a5a`, margin-top 5px.
   - Urban/Rural segmented buttons (`.pa-ur`): flex, 14.5px/600, border `#767676`, white bg, padding 10px, min-height 44px, radius 0; `.on` = bg `#01411c`, white text.
   - Submit (`.pa-submit`): full width, bg `#01411c`, white, 16.5px/800, padding 14px, min-height 50px, radius 0, border 0; hover `#012d13`.
   - Error (`.err`): hidden until `.show`, `#b3261e`, 13.5px.
8. **Companies table** (`.pa-box` + `<table>`): full width, `border-collapse`, 14px; `th/td` border `#c9d4cb`, padding `9px 12px`, left-aligned, top-aligned; `thead th` bg `#e9f2ea`, 12.5px, UPPERCASE, letter-spacing `.04em`, `#01411c`. Company cell: code bold 800 `#01411c` (`.co`) + full name on next line 12.5px `#555` (`.full`). **Live table has 13 rows — see §8.**
9. **Bill result box** (`.pa-result`, same `.pa-box` pattern, margin-top 18px): head = "Bill Detail" + "Sample bill" pill; table rows: label | value; amount 21px/800 `#01411c` (`.pa-bill-amount`).
10. **Footer** (`.pa-foot`, margin-top 20px, bg `#01411c`, color `#d9ecdd`, 12.5px, centered, padding `13px 16px`, line-height 1.6): one line. **Live mapping problem — see §6.3:** the live footer carries mission + legal disclaimer + link columns (SEO/legal requirement). It cannot collapse to one line; keep the full footer content, restyled in A tokens (green bg, `#d9ecdd` text).

### 1.3 What A does NOT have

No rounded corners, no shadows, no gradients, no hero band, no trust chips, no cards grid, no bottom nav, no greeting. The checker is a bordered box, not a floating card.

---

## 2. Direction B — exact tokens & structure (mobile, <1024px)

Source: `.pb*` rules in the prototype. All values verified by reading the file (grep counts: `#1e9e4a` ×8, `#14743a` ×4, `#eefaf0` ×2, `#14532d` ×1, `#17301d` ×2).

### 2.1 Tokens

| Token | Value | Where |
|---|---|---|
| Bright green (primary) | `#1e9e4a` | Header bg, chip `.on` border + ini bg, seg `.on`, submit bg, tabbar `.on` |
| Deep green | `#14743a` | Chip ini text, receipt tag, "View full bill" button text, lang-toggle `.on` text |
| Amount green (darkest) | `#14532d` | Receipt amount value (36px) |
| Ink | `#17301d` | Body text on `#f5f8f5` |
| Page bg (outside phone) | `#e7efe8` | Prototype chrome only — NOT used live (live page bg is the screen itself) |
| Screen bg | `#f5f8f5` | App surface |
| Card bg | `#ffffff` | Checker card, receipt |
| Muted green-grey | `#4c6a53` | Field labels, seg buttons |
| Faint grey-green | `#7b8f7f` | Hints, tabbar links |
| Row label grey | `#68796c` | Receipt row labels |
| Chip border | `#e0e9e1` | Chips, inputs, tabbar top border |
| Chip ini bg | `#e9f6ec` | Unselected chip circle |
| Light tint | `#eefaf0` | Chip `.on` bg, "View full bill" btn bg |
| Header pale text | `#d8f3de` | Greeting + sub on green header |
| Seg track bg | `#edf3ed` | Urban/Rural segmented control |
| Input bg | `#fbfdfb` | Resting input; focus = white + border `#1e9e4a` |
| Due pill | bg `#fef3c7`, text `#92400e` | Amber pill — the ONLY amber in B (due-date badge) |
| Submit active | `#17853d` | Pressed state |
| Card shadow | `0 8px 22px rgba(16,46,24,.12)` | Checker card |
| Screen shadow | `0 14px 34px rgba(16,46,24,.18)` | Prototype phone frame only — NOT used live |
| Corner radii | Header bottom `0 0 26px 26px`; card `22px`; chips `16px`; ini circle `50%`; input `14px`; seg track `13px` / seg buttons `10px`; submit `16px`; receipt top `18px 18px 0 0`; "View full bill" `13px`; due pill `999px` | |
| Font | **Nunito** 500/600/700/800/900, fallback "Segoe UI", sans-serif | |

### 2.2 Structure (top to bottom, single column, max-width 430px in the prototype — live: full viewport width, content max-width ~430–480px centered)

1. **Green header** (`.pb-head`, bg `#1e9e4a`, white text, padding `20px 20px 60px`, bottom radius `26px`):
   - Top row: brand left (white rounded-square dot 30×30, radius 9px, green bolt inside; name 16.5px/900) + **EN/UR toggle right** (border `rgba(255,255,255,.65)`, `button.on` = white bg + `#14743a` text).
   - Greeting (`.pb-hi`): 13.5px/700, `#d8f3de`, margin `20px 0 2px` — prototype text "Assalam-o-Alaikum" (Urdu: السلام علیکم).
   - H2: 25px/900, line-height 1.2, margin 0.
   - Sub (`.pb-sub`): 14px/600, `#d8f3de`, line-height 1.45, margin-top 6px.
2. **Checker card** (`.pb-card`, white, radius `22px`, margin `-40px 16px 0` — overlaps the header, shadow, padding `20px 18px 22px`, `position: relative`):
   - Field label: 12.5px/800, UPPERCASE, letter-spacing `.05em`, `#4c6a53`, margin-bottom 8px.
   - **DISCO chips** (`.pb-chips`): horizontal scroll row (`overflow-x: auto`, `scrollbar-width: none`, gap 9px, padding-bottom 8px). Each chip (`.pb-chip`): fixed 74px wide, padding `10px 4px 9px`, bg white, border `2px #e0e9e1`, radius `16px`, column flex, gap 6px. Inside: circle (`.ini`, 38px, `50%`, bg `#e9f6ec`, text `#14743a`, 12.5px/900 — first 2 letters of the code, e.g. LE/ME/KE) + name (`.nm`, 11px/800, `#33503a`, centered, line-height 1.15). Selected (`.on`): border `#1e9e4a`, bg `#eefaf0`, circle bg `#1e9e4a` white text.
   - **R-13 / R-KE (mandatory): the live chip row has 13 chips — all of `DiscoCatalog.All` (12, incl. HAZECO and K-Electric) + AJKED. See §8.** The prototype has 11 and no KE chip in the combined mobile view — do not copy that.
   - Reference input: width 100%, border `2px #e0e9e1`, radius `14px`, bg `#fbfdfb`, 17px/700, padding 14px, color `#17301d`; focus: border `#1e9e4a`, bg white, no outline.
   - Hint: 12px/600, `#7b8f7f`, margin-top 6px.
   - Area segmented control (`.pb-seg`): bg `#edf3ed`, radius `13px`, padding 4px, gap 4px; buttons 15px/800, `#4c6a53`, padding 11px, radius `10px`, min-height 46px; `.on` = bg `#1e9e4a`, white.
   - Error (`.err`): same as A.
   - Submit (`.pb-submit`): full width, margin-top 20px, bg `#1e9e4a`, white, 17.5px/900, padding 16px, radius `16px`, min-height 58px; `:active` bg `#17853d`.
3. **Bill receipt** (`.pb-receipt-wrap`, margin `20px 16px 0`):
   - Receipt (`.pb-receipt`): white, radius `18px 18px 0 0`, padding `20px 20px 16px`.
   - Head row: `LESCO · Electricity Bill` 16.5px/900 + "Sample" pill (`#14743a`, bordered, 11px/700, radius 999px).
   - Dashed divider (`.pb-dash`): `border-top: 2px dashed #d7e2d8`, margin `14px 0`.
   - Rows (`.pb-row`): flex space-between, gap 14px, 14.5px, padding `4px 0`; label span `#68796c`/600, value b 800 right-aligned.
   - Amount block (`.pb-amount`, centered, padding `8px 0 2px`): label 12px/800 UPPERCASE letter-spacing `.06em` `#68796c`; value 36px/900 `#14532d`, line-height 1.15.
   - Due pill (`.pb-due`): centered, `width: fit-content`, bg `#fef3c7`, text `#92400e`, 800, 13.5px, padding `6px 14px`, radius 999px, margin `10px auto 2px`.
   - "View full bill" button (`.pb-full`): full width, margin-top 14px, bg `#eefaf0`, text `#14743a`, 15px/900, padding 13px, radius `13px`, min-height 48px.
   - **Zigzag tear-off edge** (`.pb-zigzag`, height 12px, two 45° linear-gradients, `background-size: 16px 32px`, `background-position: 0 -16px`) — the receipt's bottom edge.
4. **Bottom tab bar** (`.pb-tabbar`, flex, `border-top: 1px solid #e0e9e1`, white bg, margin-top 22px in prototype):
   - 4 tabs, each `flex: 1`, column, gap 3px, padding `10px 2px 12px`, min-height 56px, 11px/800, color `#7b8f7f`; active (`.on`) = `#1e9e4a`.
   - Tabs (prototype): **Home** (house icon), **My Bills** (document icon), **History** (clock icon), **Support** (help-circle icon). Icons are 21×21 inline SVG, `stroke="currentColor"`, stroke-width 2.2.
   - **Live mapping — see §6.4:** the live site has no "My Bills" or "History" page. Tab destinations are specified in §6.4. Live: the tab bar is `position: fixed; bottom: 0` (the prototype's is in-flow at the end of a phone screen; a real site needs it pinned), with `padding-bottom` on `<body>` so content is not hidden behind it, and `env(safe-area-inset-bottom)` support.

### 2.3 What B does NOT have

No desktop nav bar, no dropdown menus, no companies table, no hero trust chips, no footer columns, no select dropdown (chips replace it). The page is: green header → one card → receipt → tab bar.

---

## 3. Direction C — skimmed, NOT used

Serif editorial (Source Serif 4 + Playfair Display, paper `#fdfcf8`, ink `#141414`, single green accent `#01411c`). Not approved; no tokens from C enter the build. Note for the record: the task brief's token list mixes C tokens into the verification set — `#141414` and `#fdfcf8` are **C-only** and must NOT be used for A or B (A ink is `#1b1b1b`, B ink is `#17301d`).

---

## 4. Prototype Urdu strings (EN/UR toggle source text)

The prototype implements the toggle with `data-en` / `data-ur` attributes (+ `data-en-ph` / `data-ur-ph` for placeholders) and a `setLang()` that swaps `textContent`/`placeholder`, sets `data-lang` + `dir="rtl"|"ltr"` on the prototype root, and switches the font via `.proto[data-lang="ur"] :is(h1,h2,h3,h4,p,a,button,label,span,strong,small,td,th,li,div,input,select,option) { font-family: "Noto Nastaliq Urdu", "Source Serif 4", serif !important; line-height: 2.05; letter-spacing: normal !important; }`. Numeric inputs keep `direction: ltr` (`.proto[data-lang="ur"] input.num { line-height: 1.4; }`, `input.num { direction: ltr; text-align: left; }`).

Reuse these translations verbatim in the live i18n dictionary (§7). Complete inventory from the prototype (A + B + shared):

| English | Urdu |
|---|---|
| iWAPDA Bills | آئی واپڈا بلز |
| Online electricity bill check — all Pakistan | آن لائن بجلی کا بل چیک کریں — پورے پاکستان کے لیے |
| Home | ہوم |
| Check Bill | بل چیک کریں |
| Companies | کمپنیاں |
| Help | مدد |
| NOTICE | نوٹس |
| Enter the 14-digit reference number printed on your previous bill to view the latest bill for any electricity company in Pakistan. | پاکستان کی کسی بھی بجلی کمپنی کا تازہ بل دیکھنے کے لیے پچھلے بل پر چھپا ہوا 14 ہندسوں والا حوالہ نمبر درج کریں۔ |
| Check Your Bill | اپنا بل چیک کریں |
| Electricity Company | بجلی کی کمپنی |
| Reference Number | حوالہ نمبر |
| e.g. 04115111184500 (placeholder) | مثلاً 04115111184500 |
| 14-digit number printed on your bill. | آپ کے بل پر چھپا ہوا 14 ہندسوں کا نمبر۔ |
| Customer ID (optional) | کسٹمر آئی ڈی (اختیاری) |
| If printed on your bill (placeholder) | اگر بل پر چھپا ہو |
| Area | علاقہ |
| Urban / Rural | شہری / دیہی |
| Please enter your reference number. | براہ کرم اپنا حوالہ نمبر درج کریں۔ |
| View Bill | بل دیکھیں |
| All Electricity Companies | تمام بجلی کی کمپنیاں |
| Company / Coverage Area | کمپنی / علاقہ |
| Bill Detail | بل کی تفصیل |
| Sample bill / Sample | نمونہ بل / نمونہ |
| Consumer Name / Consumer | صارف کا نام / صارف |
| Reference No. | حوالہ نمبر |
| Units Consumed / Units used | استعمال شدہ یونٹس |
| Due Date | ادائیگی کی آخری تاریخ |
| Amount Payable / Amount payable | قابل ادائیگی رقم |
| 25 Nov 2026 | 25 نومبر 2026 |
| iWAPDA Bills — an online facility to check electricity bills for all companies in Pakistan. | آئی واپڈا بلز — پاکستان کی تمام کمپنیوں کے بجلی کے بل چیک کرنے کی آن لائن سہولت۔ |
| Assalam-o-Alaikum | السلام علیکم |
| Check your electricity bill | اپنا بجلی کا بل چیک کریں |
| Enter your reference number — your bill appears in seconds. | حوالہ نمبر درج کریں — آپ کا بل چند سیکنڈ میں حاضر۔ |
| Select company | کمپنی منتخب کریں |
| Reference number | حوالہ نمبر |
| 14-digit reference number (placeholder) | 14 ہندسوں والا حوالہ نمبر |
| Printed on your previous bill. Customer ID works too. | پچھلے بل پر چھپا ہوتا ہے۔ کسٹمر آئی ڈی بھی چلتی ہے۔ |
| Electricity Bill | بجلی کا بل |
| Pay by 25 Nov 2026 | ادائیگی کی آخری تاریخ: 25 نومبر 2026 |
| View full bill | مکمل بل دیکھیں |
| My Bills | میرے بل |
| History | تاریخچہ |
| Support | مدد |

**RTL handling in the prototype:** `dir="rtl"` is set on the prototype root (`.proto`), not on `<html>`; the font switch is scoped to that root. The live site must set `dir` + `lang` on `<html>` (see §7.3). Numbers, reference numbers, amounts and dates always stay LTR (`.num` rule).

**Coverage gap (important):** the prototype translates ONLY chrome/checker/result labels. It has no Urdu for hero copy, section headings, FAQs, guides, DISCO descriptions, footer mission/disclaimer, or error text from the server. The live toggle inherits exactly that scope (§7.2).

---

## 5. Current repo audit (what the implementer is restyling)

### 5.1 Layout & global

**`Views/Shared/_Layout.cshtml`** (86 lines) — `<html lang="en">`, viewport, title/description/keywords from `Content` (`brand/layout.*`, fallback strings), `theme-color #059669`, emerald bolt favicon (data-URI SVG, `#059669` bg + white bolt), robots noindex on `/admin`, OG tags (`og:locale en_PK`, canonical self-URL). Fonts: **Plus Jakarta Sans 600–800 + Inter 400–600** (Google Fonts). **Tailwind Play CDN** (`https://cdn.tailwindcss.com`, preflight OFF, config extends `primary #059669/#047857/#ECFDF5`, `accent #F59E0B`, `fontFamily display/sans`). Stylesheet `~/css/site.css`. Admin strip (signed-in only) with Content-driven links — note one hardcoded link: `<a href="/admin/content">Content</a>`. Body: `_SiteHeader` → `<main id="main">` → `_SiteFooter` → scripts `nav.js`, `site.js`, `bill-checker.js` (+ per-page `Scripts` section).

**`Views/Shared/_Layout.cshtml.css`** — default ASP.NET scaffold CSS (`.navbar-brand`, `.btn-primary #1b6ec2`, `.nav-pills`…). No live markup uses these classes. Dead file; see §10.

**`wwwroot/css/site.css`** (2,141 lines) — current design system. `:root` tokens: `--primary #059669` (emerald), `--primary-hover #047857`, `--primary-light #ecfdf5`, `--hero-band #d1fae5`, `--accent #f59e0b` (amber), `--bg-body #f8fafc`, `--bg-surface #fff`, `--text-main #0f172a`, `--text-muted #475569`, `--border-subtle #e2e8f0`; type scale Plus Jakarta Sans headings / Inter body (`--text-display clamp(34px,4.2vw,44px)` … `--text-caption 12.5px`); spacing `--s-1..s-6` (8–64px), `--section 64px`; radii `--r-sm 6px / --r-md 8px / --r-lg 16px` (999px only for chips/pills); shadows sm/md/xl; `--wrap min(1160px, 100% - 40px)`; `--header-h 64px / --header-h-mobile 60px`. Buttons: one spec, 48px, 8px radius, `.btn-gold` = flat emerald pill (name kept from old theme), `.btn-dark` ink, `.btn-ghost` white, `.btn-light` white-on-dark. Inputs: 52px, 8px radius. Header: **sticky glassmorphism** (translucent white + backdrop blur, `.is-scrolled` shadow). Existing breakpoints: `@media (min-width: 768px)` (bill-tool roomier), `(max-width: 1080px)`, `(max-width: 960px)`, `(max-width: 800px)`, `(min-width: 768px) and (max-width: 960px)`, `(max-width: 767px)`, `(max-width: 640px)`, `(max-width: 480px)`, `@media print`, `@media (prefers-reduced-motion: reduce)`. **No dark mode anywhere** (prototype shell had one; A/B themselves are light-only — do not add dark mode).

### 5.2 Header — `Views/Shared/_SiteHeader.cshtml` (147 lines)

- Skip link (hardcoded "Skip to content").
- `<header class="site-header" id="site-header">`: brand (`.mark` span with bolt SVG — white bolt + **amber secondary bolt `#f59e0b`**; brand name `Content brand.name` + tagline `brand.tagline`), hamburger `.nav-toggle` (aria "Open menu", controls `#mobile-drawer`), desktop `.primary-nav` (Home link + `SiteNav.PrimaryMenus` dropdown/mega menus with `.nav-trigger` + `.nav-panel`, `IsActive`/`IsMenuActive` logic), gold CTA `.btn-gold` ("Check bill →", href `#bill-form` or `/#bill-form`).
- Mobile drawer (`<aside class="mobile-drawer">`, `role="dialog"`, `aria-modal`, backdrop, accordions per menu, CTA first).
- `SiteNav.PrimaryMenus` (from `Services/SiteNav.cs`): `discos` (DISCOs — mega menu, all 13 landings), `regions` (By Region), `tools` (Calculators & Utilities), `guides` (Guides & Support). Menu labels/titles/descriptions are Content-driven (`Content.MenuLabel`, `Content.NavTitle`, `Content.NavDescription`).
- **No language toggle exists today** — it is new markup (see §7.1).

### 5.3 Checker — `Views/Shared/_BillChecker.cshtml` (161 lines)

The shared checker (homepage + every DISCO landing). **Binding contract — DO NOT CHANGE:** `<form id="bill-form" asp-controller="Bill" asp-action="Open" method="post">`, hidden `Region` + `SearchBy`, field names `Company`, `Region`, `SearchBy`, `Number`, `Ru`; antiforgery token. Driven by `wwwroot/js/bill-checker.js` (by id).

Current structure:
- **Disco tabs** (`.disco-tabs`): only **7** links — `mepco, lesco, iesco, fesco, gepco, pesco, qesco` — to DISCO landing pages (`SiteNav.DiscoLandings`), `aria-current="page"` on the active one. These are *navigation links*, not in-form selection. HAZECO, TESCO, HESCO, SEPCO, KE, AJKED have no tab.
- Form card: Tailwind utility classes inline (`max-w-3xl mx-auto bg-white rounded-2xl shadow-xl shadow-slate-200/60 border border-slate-200`) — these MUST be removed/replaced; they hard-code the old rounded-card look and will fight both A (square) and B (22px card) styling.
- `data-msg-*` / `data-label-*` attributes carry Content-driven JS strings (no-company, short-id, short-ref, checking, submit, KE submit, sample number `14151123456789`).
- Head: `h2` (`home/checker.heading`) + intro (`home/checker.intro`) + green pill (`home/checker.live`, "● LIVE DISCO SERVER" — with v3 fallback remap: stored v2 "● Live" is rewritten in Razor).
- Search-mode segmented toggle (`#search-mode-toggle`): "14-Digit Reference Number" / "10-Digit Customer ID" (`data-search-type`, `aria-pressed`). **Note:** the prototype has NO RefNo/CustomerID mode toggle (its Customer ID is a separate optional field). The live toggle stays; restyle it as A `.pa-ur` / B `.pb-seg`.
- Company `<select id="Company">`: all 12 `DiscoCatalog.All` entries (`data-region`, `data-pitc`, `data-short`), option text = short name — HQ city (`Content.DiscoShortName` / `Content.Headquarters`). Placeholder "Select provider".
- Number field (`#pitc-fields`): label, "Try Sample" button, `#Number` input (`inputmode numeric`, `maxlength = Model.MaxDigits`, placeholder switches refno/appno via `data-placeholder-*`), digit counter `#digit-counter` ("N / 14 digits", `aria-live="polite"`), visually-hidden hint.
- `#pitc-meta`: U/R radio pills (`#ru-row`, `role="radiogroup"`) — labels **hardcoded** "U — Urban" / "R — Rural" (no Content key); "Where can I find my reference number?" text-link opens the modal.
- `#ke-note` (hidden): shown when KE is selected — title/body/CTA are Content (`home/checker.ke.*`), external link to `https://ke.com.pk/bills-e-payments/`.
- Action row: "Save reference number on this device" checkbox (`#save-ref`) + submit `#open-bill` (`.btn-gold`, `#submit-label`).
- Hint paragraph + `#recent-bar` (hidden; `#recent-chips` filled from localStorage by JS).
- v3 label remaps in Razor: stored "Check Bill" → "Check Duplicate Bill →"; stored "Checking bill..." → "Fetching live bill (10–20s)...". Keep this logic; it is Content-compat behavior, not styling.

### 5.4 Reference guide modal — `Views/Shared/_ReferenceGuideModal.cshtml` (75 lines)

Native `<dialog id="ref-help-modal">`, opened by `#ref-help-open`, driven by `bill-checker.js`. Title/lead/legend steps/CTA are Content (`home/refhelp.*`). **Hardcoded inside the mock bill:** "Multan Electric Power Company", "Duplicate Bill", field labels "Reference No. / Code / Customer ID / Consumer Name / Billing Month / Amount Payable", sample values "14151123456789", "U", "1234567890", "As printed on the bill", **"Dec 2026"**, "Shown on the duplicate bill". The "Dec 2026" sample date goes stale in January 2027 — see §10.

### 5.5 Homepage — `Views/Home/Index.cshtml` + `Views/Home/_HomeSections.cshtml`

- `Index.cshtml`: `.hero-band` > `.wrap` > hero (`eyebrow`, `h1` with `.grad` highlight span, lead, 4 trust chips `hero.trust.1–4`) → `_BillChecker` → trust strip (4 stats: "12" companies / "5" regions / "10–20 sec" / "Rs 0") → DISCO hub (`band--white`): section head, region filter chips (`data-filter`, all 5 regions + "Kashmir & GB"), `#disco-grid` with 12 `_DiscoCard` partials + a hardcoded **AJKED card** (uses `SiteNav.DiscoLandings` `/ajked-bill` + Content keys `home/disco.ajked.*`) → `_HomeSections` → `LatestContent` component → `_ReferenceGuideModal` → FAQ JSON-LD.
- `_HomeSections.cshtml`: How-it-works (4 steps, `Content.HowSteps()`), Tools & calculators (3 tool cards, `Content.ToolCards()`, hrefs `/bill-calculator`, `/peak-hours-guide`, `/unit-rates-tariff`), Bill charges/taxes list (`Content.Charges()`), Home FAQs (`Content.HomeFaqs()`, `<details>` accordions). All copy Content-driven.
- `_DiscoCard.cshtml`: article card — monogram badge (first letter of short name), short name, full name, coverage, region badge (uppercased, KPK special-cased), footer with "Check bill →" (`#bill-form` anchor) + "Learn more". `data-regions="A|B"` drives the JS region filter.
- `_ServiceSections.cshtml`: **referenced nowhere** (grep: zero usages in Views/Controllers/Program.cs). Dead partial; do not wire it in, do not delete without confirming (see §10).

### 5.6 Bill result — `Views/Bill/Result.cshtml`

`.wrap` > `.result-hero`: back link ("← New search", `bill/result.back`), Print button (`#print-bill`, `bill/result.print`), eyebrow ("{company} · Bill found"), `h1` = consumer name (or company full name), meta line (company · Code U/R · bill month), pay grid (Payable within due date / Payable after due date, amounts + due-date sub). Then `dl.result-stats` (6 stats: Reference, Customer ID, Bill month, Due date, Units consumed, Reference code). Then `.bill-shell`: head ("Official duplicate bill" / "Source: PITC duplicate-bill portal"), loading text, **`<iframe id="bill-frame">` to `Bill/Document`** (the PITC duplicate bill HTML — third-party content, cannot be restyled), auto-height via `postMessage` (`source: "wapda-bill"`), print via `frame.contentWindow.print()`. Actions: Check bill / Find reference number / Visit FAQs. All labels Content (`bill/result.*`, `brand/common.*`).

**`Views/Bill/Ke.cshtml` / `Missing.cshtml`**: `.empty-state` pages (icon, eyebrow, h1, body, action buttons), all Content-driven (`bill/ke.*`, `bill/missing.*`, `faqs/find.*`). Restyle to tokens only; no structural change. `Ke.cshtml` uses some Tailwind utilities — same treatment as §5.3.

### 5.7 Other pages rendering site chrome

All views use `_Layout` via `Views/_ViewStart.cshtml` (`Layout = "_Layout"`), so the A/B header, toggle, tab bar and footer restyle applies site-wide automatically. Pages needing only token restyling (no per-file structural edits expected): `Views/SeoPages/*` (About, Contact, Disclaimer, Disco, Guide, Legal, Privacy, Region, Terms, Tool + `_LegalChrome/_LegalHeader/_LegalNav/_LegalSections`), `Views/Blog/*` (Index, Detail), `Views/Info/*` (Faqs, FindNumber, Offices, Resources), `Views/Home/Privacy.cshtml`, `Views/Shared/Components/LatestContent/Default.cshtml`. `Views/SeoPages/Disco.cshtml` additionally embeds `_BillChecker` (with `vm = null` when the company is null — i.e. **the AJKED landing page currently shows no checker**; see §8.2) plus coverage pills, how-steps, related DISCO grid.

### 5.8 JS

- **`wwwroot/js/bill-checker.js`** (438 lines): guards `if (!form) return`; element handles by id (`bill-form`, `Region`, `Company`, `SearchBy`, `Number`, `digit-counter`, `ru-row`, `ke-note`, `pitc-fields`, `pitc-meta`, `open-bill`, `submit-label`, `save-ref`, `try-sample`, `recent-bar`, `recent-chips`, `search-mode-toggle`, `ref-help-modal`, `ref-help-open/close/dismiss`); input sanitisation (digits only), mode switching, `syncCompany()` (KE ↔ PITC fields, submit label swap via `data-label-ke` / `data-label-check`, placeholder swap, `maxlength`), recent searches in localStorage (key + max count in file — read before touching), submit validation + loading state (reads `data-msg-*`), modal open/close (dialog API), error alert injection (`.alert` inserted after `.bill-tool__head`).
- **`wwwroot/js/nav.js`** (288 lines): header `.is-scrolled` (>4px), desktop dropdown/mega panels (`.nav-trigger` / `.nav-panel`, `.is-open`, keyboard nav, focus trap helpers), mobile drawer open/close + `body.nav-open`, accordions (`[data-accordion]`), footer accordions (`[data-footer-col]`), back-to-top (`#back-to-top`).
- **`wwwroot/js/site.js`** (24 lines): homepage DISCO region filter only (`[data-filter]` × `#disco-grid .disco-card`, toggles `.is-hidden`).
- Tailwind utilities are also used in Admin views (`EditCareer`, `EditGuide`, `Seo`, `ContentGroup`) — **admin is out of scope; the Tailwind CDN must stay as long as any view uses it** (see §9, `_Layout.cshtml`).

### 5.9 Content — admin-editable vs hardcoded

**Admin-editable: 512 fields in 11 groups** (`Services/ContentDefaults.cs`, `TotalFields`; `ContentSettingsService` / `SiteContent` serve them; `Content.Get(group, key, fallback)` in Razor). Groups: `brand` (Brand & layout), `home` (Homepage), `sections` (Home sections), `faqs` (FAQs, resources & help pages), `providers` (Providers / DISCOs — incl. per-DISCO short/full names, coverage, HQ, notes; 128 fields), `regions` (Regional hubs), `tools` (Tools & guides), `guides` (Guides & careers pages), `legal` (Legal pages), `bill` (Bill result & errors), `contact` (Contact). The `home` group alone has ~72 fields (hero, checker, trust strip, disco hub, ref-help). **Every user-visible string in §§5.2–5.7 that comes from `Content.Get` is admin-editable and must keep rendering from the same key** — the redesign changes CSS/classes around it, never the key or the fallback English text, except where §9 explicitly says a fallback changes (none planned).

**Hardcoded (NOT admin-editable) — the complete inventory the implementer must know:**

| Location | Hardcoded string | Handling in v4 |
|---|---|---|
| `_BillChecker.cshtml:126–127` | "U — Urban" / "R — Rural" radio labels | Add to i18n dictionary (§7); English stays as-is |
| `_ReferenceGuideModal.cshtml` | Mock-bill labels + sample values: "Multan Electric Power Company", "Duplicate Bill", "Reference No.", "Code", "Customer ID", "Consumer Name", "Billing Month", "Amount Payable", "As printed on the bill", "Shown on the duplicate bill", "14151123456789", "U", "1234567890", **"Dec 2026"** | Mock-bill labels → i18n dictionary; sample values/data stay as-is; "Dec 2026" → see §10 (stale-date risk) |
| `_Layout.cshtml:61` | Admin-strip link "Content" | Leave (admin-only chrome) |
| `_SiteHeader.cshtml:14` | Skip link "Skip to content" | Add to i18n dictionary (or leave English; decide in implementation — it is invisible until focused) |
| `_SiteHeader.cshtml` | aria-labels "Open menu", "Close menu", "Site menu", "Menu" (title is Content `brand/nav.mobile.title`) | aria-labels → i18n dictionary (aria, not visible text) |
| `_SiteFooter.cshtml` | Back-to-top arrow "↑" (label is Content `brand/backtotop`) | Leave |
| `_DiscoCard.cshtml` / `Index.cshtml` | Region badge uppercasing (`.ToUpperInvariant()`), monogram first letter | Leave (derived, not copy) |
| `Result.cshtml` | "—" fallbacks, "Rs " prefix, "Code U/R" | Leave (data formatting) |
| `DiscoCatalog.cs` | DISCO short/full names, coverage, colors per company | Leave — catalog is data, not copy; chip/table text comes from here via `Content.DiscoShortName/FullName/Coverage` |
| All views | Numbers, dates, amounts from PITC (`Summary.*`) | Never translated; always LTR (§7.3) |

**Stale-count copy (admin must fix in Admin → Site Content, NOT code):** `home/hero.trust.4` = "All 12 DISCOs" and `home/trust.1.value` = "12" both say 12; the site has 13. After the 13-DISCO requirement lands, an admin (or Saad) updates these two values to 13. Likewise `brand/footer.disclaimer` lists only 10 companies (omits HAZECO, TESCO, AJKED) — admin copy, flag to Saad, do not silently rewrite legal text in code.

---

## 6. Responsive breakpoint plan (1024px)

### 6.1 Mechanism

- **One breakpoint: `1024px`.** All A styles live under `@media (min-width: 1024px)` (or as the base with B overriding below — implementer chooses, but the file must read as: base = mobile-first B, `@media (min-width: 1024px)` = A; this matches the existing mobile-first habits in `site.css` and keeps the 1024 switch in exactly one place).
- **Same DOM, restyled.** One `_Layout`, one `_SiteHeader`, one `_BillChecker`, one `_SiteFooter`. No duplicate mobile/desktop markup for chrome, header, footer, or checker (duplicated markup would double the Content-key surface and drift).
- **New tokens:** add a v4 token block at the top of `site.css` (`--pk-green: #01411c`, `--pk-green-dark: #012d13`, `--app-green: #1e9e4a`, `--app-green-deep: #14743a`, `--app-green-amount: #14532d`, `--app-ink: #17301d`, `--app-tint: #eefaf0`, `--app-chip-line: #e0e9e1`, `--app-muted: #4c6a53`, `--app-faint: #7b8f7f`, `--a-ink: #1b1b1b`, `--a-muted: #5a5a5a`, `--a-table-head: #e9f2ea`, `--a-table-line: #c9d4cb`, `--a-box-line: #8a9a8e`, `--a-input-line: #767676`, `--a-notice: #f2f7f2`, `--due-bg: #fef3c7`, `--due-text: #92400e`). Old tokens (`--primary #059669` etc.) stay until the last usage is gone, then are removed — do not leave two greens live side by side. `theme-color` → `#01411c`; favicon bolt → `#01411c` bg, single bolt, **no amber**.
- **Fonts:** replace the Google Fonts link with Public Sans (400;500;600;700;800) + Nunito (500;600;700;800;900) + Noto Nastaliq Urdu (400;600;700). Body font-family switches by breakpoint: A = Public Sans; B = Nunito; Urdu mode overrides both (see §7.3).
- **Reconcile old breakpoints:** existing `768/800/960/1080px` rules (notably the `@media (min-width: 768px)` bill-tool rule and the `max-width: 1080/960/800/767/640/480` block at the end of `site.css`) must be reviewed line by line — any rule that sets radius, shadow, header style, or checker layout now belongs under the 1024 switch. Delete or re-scope conflicts; do not layer a second breakpoint system on top.
- **Touch targets:** B submit 58px, inputs 14px padding, chips 74px wide — all ≥44px. A min-heights (44px nav links, 44px segmented buttons, 50px submit) already meet this.

### 6.2 What hides / shows at the switch

| Element | ≥1024px (A) | <1024px (B) |
|---|---|---|
| Flag strip (6px green/grey) | Shown | Hidden (B has no flag strip) |
| Topbar green `#01411c` + square toggle | Shown (this IS the header) | Hidden as a bar — header becomes the B green hero header (same `<header>` element, restyled; see §6.3) |
| Desktop nav bar (uppercase links, 3px green rule) | Shown | Hidden; replaced by hamburger + drawer (existing) + bottom tab bar (new) |
| Hamburger `.nav-toggle` | Hidden | Shown |
| Mobile drawer | Available (hidden until opened) | Available (hidden until opened) |
| Hero band / h1 / lead / trust chips | Shown (A: flat white, no band bg — the current `.hero-band #d1fae5` emerald band is REMOVED; hero becomes plain white with the notice box below it per prototype A) | Restyled as B header: eyebrow → greeting slot, h1 → 25px/900 white on green, lead → pale sub, trust chips → **hidden** (B has no trust chips; see §10 decision note) |
| Notice box | Shown | Hidden (B has no notice; its one-line sub covers it) |
| Checker: box-head + select + radios | Shown (A) | Card: chips replace the select visually (select kept in DOM, visually hidden — see §6.3), segmented control becomes `.pb-seg`, submit becomes green 16px-radius 58px |
| Disco tabs (7 links) | Shown, restyled flat (see §6.3 decision) | Hidden |
| Companies: table (A) vs cards (B) | Table rows (13 rows) | Cards grid (existing `_DiscoCard`, B-styled, rounded 22px) |
| Trust strip (4 stats) | Shown, restyled as A ruled row | Shown below checker, B-styled (or hidden — implementer decides; default: show, stacked) |
| How/Tools/Charges/FAQ sections | Shown, A-styled (bordered boxes, square corners) | Shown, B-styled (rounded white cards on `#f5f8f5`) |
| Footer columns + mission + disclaimer | Shown, A-styled (green bg, `#d9ecdd` text, links pale) | Shown, stacked, accordions (existing mobile behavior), B-styled; **plus `padding-bottom` on body for the fixed tab bar** |
| Bottom tab bar | Hidden (`display: none`) | Shown, `position: fixed; bottom: 0; left: 0; right: 0; z-index: 60`; body `padding-bottom: calc(64px + env(safe-area-inset-bottom))` |
| Back-to-top button | Shown (restyled) | Hidden while tab bar is visible (they would collide); tab bar's Home covers the same need |
| Result page: table (A) vs receipt (B) | Boxed table, amount 21px `#01411c` | Receipt card + zigzag + due pill + "View full bill" scrolls to `.bill-shell` iframe |

### 6.3 Same-DOM restyle — the hard mappings (implementer must solve these, not duplicate markup)

1. **Header, one element, two looks.** `_SiteHeader`'s `<header class="site-header">` is the A topbar at ≥1024px (green bg, brand + toggle + nav below it) and the B green hero header at <1024px (tall green block, brand + toggle top row, then greeting/h1/sub — which come from the homepage hero, NOT the header). Concretely: on mobile the hero's eyebrow/h1/lead are visually absorbed into the green header block (CSS: `.hero-band` gets the green bg + bottom radius on mobile and its top padding collapses against the header; the header itself stays short — brand row + toggle + hamburger only). The implementer must achieve the "one big green block" with CSS alone (negative margins / background bleed), not by moving hero markup into the header partial. On non-homepage mobile views the header is just the short green brand row (no greeting) — acceptable; the greeting/h1/sub exist only on the homepage hero.
2. **Nav: A bar vs B drawer.** The A nav bar (uppercase links + 3px green rule) is the existing `.primary-nav` restyled; dropdown/mega panels keep working via `nav.js` (unstyled panels must be re-skinned: white panel, green hover, square corners on desktop; on mobile the panels are irrelevant — the drawer accordions are the nav). The gold CTA button (`.btn-gold`) becomes a square green button on desktop A ("Check bill →", white on `#01411c`); on mobile it lives in the drawer (existing) and the tab bar covers the CTA's job. **Amber dies:** `.btn-gold`, the amber bolt in the brand mark, and `--accent #f59e0b` are removed/recolored everywhere they render (header mark, buttons, favicon). The only amber left in the product is B's due-date pill (`#fef3c7`/`#92400e`).
3. **Checker: select (A) vs chips (B).** The `<select id="Company">` stays in the DOM at all widths (it is the binding + the `syncCompany()` source of truth). On mobile it is visually hidden (`position: absolute; opacity: 0; pointer-events: none;` — NOT `display: none`, so `bill-checker.js` change events still fire) and the **chip row drives it**: tapping a chip sets `select.value`, dispatches `change`, and `syncCompany()` does the rest (KE note, placeholders, `maxlength`, submit label). Chips are server-rendered from `DiscoCatalog.All` + AJKED (§8). On desktop the chips are hidden and the select is shown. The 7-link `.disco-tabs` row: **decision — remove it on desktop A** (the 13-row companies table directly below the checker is the navigation now; tabs duplicate the select and only cover 7 of 13). If the implementer keeps it, it must be extended to all 13 landings and restyled flat — no 7-only version ships. Default: remove.
4. **Companies: table (A) vs cards (B), same `_DiscoCard` DOM.** Do not render a `<table>` and a card grid and toggle them — that duplicates Content-key reads and the region filter. Instead: keep the article-card DOM; at ≥1024px lay each card out as a table-like row (CSS grid: monogram+names left, coverage middle, "Check bill →" right; top/bottom hairlines `#c9d4cb`; square corners; header row "Company | Coverage Area" rendered once above the grid as a styled div, not a `<table>`); at <1024px the same articles become B rounded cards. The AJKED card (hardcoded in `Index.cshtml`) follows the same treatment. The region filter (`site.js`, `data-filter`/`data-regions`) is untouched.
5. **Result page: table (A) vs receipt (B), same `Result.cshtml` DOM.** The 6-stat `dl` + pay grid become the receipt on mobile via CSS (reorder with flex/grid: head → dashed rule → rows → amount → due pill → "View full bill" button that smooth-scrolls to `.bill-shell`). The "View full bill" button is NEW markup (one button, `data-i18n` "View full bill"); on desktop it is hidden (the iframe shell is already visible). The `<iframe>` (PITC bill) is never restyled and never hidden — on mobile it sits below the receipt, exactly as B's "View full bill" implies.
6. **Footer: one line (A prototype) vs full footer (live).** Keep the full footer DOM; A styling = green `#01411c` bg, `#d9ecdd` text, pale links, centered meta row; mobile = same content stacked with existing accordions. The prototype's one-line footer is a simplification the live site cannot adopt (disclaimer + link columns are legal/SEO requirements).

### 6.4 Bottom tab bar (mobile only) — destinations

New partial `Views/Shared/_MobileTabBar.cshtml`, rendered from `_Layout.cshtml` after the footer, `hidden` at ≥1024px via CSS (not server-side — the toggle must not depend on UA sniffing).

| Tab | Icon (21px, `stroke="currentColor"`, sw 2.2, from prototype) | Destination | Active state |
|---|---|---|---|
| Home | House | `/` | `IsActive("/")` |
| My Bills | Document | `/#bill-form` (scrolls to checker; on DISCO pages `#bill-form`) | Active when path is `/` or a DISCO landing AND the checker is the focus — implementer: mark active when on home/DISCO pages (same `ctaHref` logic as the header) |
| History | Clock | `/#bill-form` + opens the recent-searches bar | **Open decision (see §10):** there is no History page. Specified behavior: tapping History navigates to the checker and expands `#recent-bar` (new tiny JS in `bill-checker.js`: if `location.hash === "#history"` or a `data-open-recent` flag, un-hide the bar and focus it; if no recents exist, show the checker with the "Recent searches" label and an empty state). Do NOT invent a `/history` route. |
| Support | Help-circle | `/faqs` | `IsActive("/faqs")` |

Labels are chrome strings → i18n dictionary (§7): Home = ہوم, My Bills = میرے بل, History = تاریخچہ, Support = مدد. Tab bar must not overlap the footer: body bottom padding (see §6.2) + `z-index` below the mobile drawer (drawer `z-index` stays above tab bar) and below the reference-guide `<dialog>` (top layer — unaffected).

---

## 7. EN/UR toggle design

### 7.1 Placement & appearance

- **One toggle component, rendered in the header** (`_SiteHeader.cshtml`, top-right of the brand row): pill in B (`border-radius: 999px`, border `rgba(255,255,255,.65)` on green), **square in A** (`border-radius: 0`, border white). Two buttons: `EN` | `اردو`. Active button: A = white bg + `#01411c` text; B = white bg + `#14743a` text. 13px/700, padding `6px 13px`, min-height 36px, `role="group"`, `aria-label="Language / زبان"`.
- The same header element serves both breakpoints, so the toggle is visible on desktop AND mobile with no duplication. (On mobile the header brand row also holds the hamburger; order: brand left, toggle + hamburger right. The toggle must not be hidden inside the drawer.)
- **Persistence:** `localStorage` key `iwapda-lang` (`"en"` | `"ur"`), default `"en"`. Read on load; a tiny inline `<script>` in `_Layout.cshtml` `<head>` (before CSS paint) applies the stored language immediately to avoid a flash of English-then-Urdu. The full dictionary/swap logic lives in the new `wwwroot/js/i18n.js`.
- **Admin pages:** the toggle is public-site chrome. Admin views keep English (no toggle in admin layout scope — admin uses the same `_Layout`; the toggle renders but admin users are a non-goal: acceptable to show it; it must not break admin pages. The language choice applies to chrome strings only, and admin pages have almost no `data-i18n` elements, so toggling there is a no-op.)

### 7.2 Mechanism — JS dictionary, NOT `data-en`/`data-ur` attributes

The prototype's `data-en`/`data-ur` attributes work because its text is static. The live site's chrome strings are **server-rendered from Content keys an admin can edit** — baking an English string into a `data-en` attribute would overwrite the admin's edit every time Urdu is toggled off. So:

- New file `wwwroot/js/i18n.js` holds **one dictionary: `{ key: { ur: "…" } }`** — Urdu only. English is never stored in the dictionary.
- Razor marks translatable chrome with **`data-i18n="key"`** (text) or **`data-i18n-ph="key"`** (placeholder). No English value is written into the attribute.
- On init, `i18n.js` records each element's **current server-rendered text as its English value** (`el.dataset.enLive = el.textContent`, placeholders likewise) — this captures the admin's current wording, whatever it is.
- Toggle to Urdu: `textContent = dict[key].ur` (skip keys with no Urdu entry — element stays English; log a console warning in development only). Toggle to English: restore `dataset.enLive`.
- Placeholders: same pattern via `data-i18n-ph` + `placeholder` attribute.
- `aria-label`s: same pattern with `data-i18n-aria` (e.g. "Open menu", "Close menu").
- The dictionary ships the §4 table (verbatim) plus the additional chrome keys below. Any string NOT in the dictionary stays English in Urdu mode — by design.

**Translated set (chrome only):** brand name stays "iWAPDA Bills" in both languages (it is a proper noun; the prototype translates it to آئی واپڈا بلز — **follow the prototype: translate it**, key `brand.name`, ur آئی واپڈا بلز), header tagline, nav Home + 4 menu labels + CTA + mobile menu title/CTA, skip link, checker heading/intro/mode buttons/labels/hints/submit/try-sample/save-ref/KE note title+body+CTA/error strings (`data-msg-*` values are swapped from the dictionary at toggle time — `bill-checker.js` must read the CURRENT label from the dictionary-aware element, not cache the English string at load; see §9), U/R labels, ref-help modal title/lead/steps/CTA + mock-bill labels, hero eyebrow/h1-parts/lead/trust chips (**decision — see below**), section eyebrow/headings/leads for How/Tools/Charges/FAQ (**decision — see below**), DISCO hub heading/lead/filter labels, result-page labels (back/print/pay-within/pay-after/stats/shell/actions), footer quick links + "Top" + copyright (copyright keeps `{year}`), tab-bar labels, "View full bill", greeting "Assalam-o-Alaikum".

**Decision required — hero & section headings (flag for Saad/parent):** hero copy (`home/hero.*`) and section headings (`sections/*`) are Content keys (admin-managed). Strictly per D5 they render as stored (English) and the toggle does NOT translate them. That means Urdu mode still shows an English hero and English section headings — the most visible text on the page. The prototype translates its (static) hero, so a user comparing prototype to live will notice. Options: (a) keep D5 strict (spec default — no new Content keys, no translation of admin copy); (b) add Urdu as a second Content value per key (schema + admin-UI change — backend work, out of scope for v4, record as a follow-up); (c) put hero/section headings in the JS dictionary anyway (breaks D5: an admin edit to the English hero would be invisible in Urdu mode and the dictionary English would be stale — NOT recommended). **Spec default is (a); if Saad wants the hero in Urdu, that is a separate v4.1 (option b).** The same applies to FAQ answers, guide/tool bodies, DISCO descriptions, footer mission/disclaimer — all stay English.

**NOT translated, ever:** DISCO codes/names (LESCO, K-Electric…), region names, reference numbers, customer IDs, amounts ("Rs 1,784"), dates from PITC, consumer names, bill months, the PITC iframe content, admin-strip text, URLs, `og:locale` / meta tags / JSON-LD (SEO stays `en_PK`).

### 7.3 RTL

- Toggle sets **`<html lang="ur" dir="rtl">`** (English: `lang="en" dir="rtl"`→`ltr`). `lang`/`dir` are set by the same inline head script + `i18n.js` (single function, single source of truth).
- Font: `html[dir="rtl"] body, html[dir="rtl"] :is(h1,h2,h3,h4,p,a,button,label,span,strong,small,td,th,li,div,input,select,option)` → `"Noto Nastaliq Urdu", "Source Serif 4", serif`, `line-height: 2.05` (prototype value), `letter-spacing: normal`. **Practical adjustment (implementer must verify visually):** Nastaliq at line-height 2.05 inside 44–58px buttons, chips (74px), nav links and the tab bar will overflow/clip. Mitigation: in RTL mode, raise `min-height` on buttons/chips/tab links (e.g. +10–14px), let chips grow wider than 74px (`min-width: 74px; width: auto`), and set `line-height: 1.4` for `.num` inputs. Verify by screenshot in Urdu mode at 360px and 1280px (see §11).
- Numbers stay LTR: `.num, [data-numeric] { direction: ltr; unicode-bidi: isolate; text-align: left; }` — reference numbers, digit counter, amounts, dates, "Rs 1,784". In RTL mode, `text-align: left` on numeric inputs (prototype rule) is kept.
- Logical properties: where the new CSS uses `left/right` (margins, paddings, borders, absolute positioning), prefer `inline-start/inline-end` (or verify the RTL flip visually). Existing `site.css` uses physical properties throughout — the implementer fixes only the v4 surfaces (header, checker, chips, tab bar, receipt, tables); a full logical-property migration of 2,141 lines is out of scope.
- The `<html dir>` change flips the whole page, including admin-managed content (which stays English but flows RTL). Acceptable: Urdu users read the chrome in RTL; English paragraphs in RTL flow are a known, acceptable mixed-direction result for v4.

---

## 8. The 13-DISCO requirement (R-13) — deviation from the prototype

### 8.1 The facts (verified in code)

- **Prototype: 11.** Direction A select/table and Direction B chips list: LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, K-Electric, TESCO. Missing: **HAZECO, AJKED**.
- **Live catalog: 12.** `DiscoCatalog.All` (`Services/DiscoCatalog.cs`) = lesco, gepco, fesco, iesco, mepco, **hazeco**, pesco, tesco, hesco, sepco, **ke**, qesco. Includes HAZECO and K-Electric; **AJKED is not in the catalog**.
- **Live site: 13.** `SiteNav.DiscoLandings` has 13 entries — the 12 catalog companies + **AJKED Bill Online (`/ajked-bill`, `CompanyCode: null`)**. AJKED exists as a landing page + a hardcoded card on the homepage (`Index.cshtml:87–106`, Content keys `home/disco.ajked.*`); it has no `DiscoCompany` record, no PITC slug (`UsesPitc` is false for entries without `Slug`), and **its landing page renders no checker** (`SeoPagesController.DiscoLanding`: `company` is null for AJKED → `vm` is null → `Disco.cshtml` omits the checker).
- **K-Electric is special but checkable-in-form:** `ke` has no `Slug` (`UsesPitc == false`), an `ExternalUrl`, and a `Note`. In the checker, selecting KE shows `#ke-note` and swaps the submit to "Open K-Electric" (`data-label-ke`). Any chip implementation must reproduce exactly that behavior for KE — a KE chip is NOT a PITC lookup.

### 8.2 Requirement R-13 (mandatory, overrides the prototype)

1. **Every company surface lists all 13:** desktop A companies table (13 rows), mobile B chip row (13 chips), desktop A company `<select>` (already 12 — add the 13th, see item 3), DISCO hub grid (already 12 cards + AJKED card = 13 — keep), desktop nav DISCOs mega menu (already 13 — keep).
2. **Chips are rendered from `DiscoCatalog.All`** (Razor `foreach`, same loop the `<select>` uses), so a future catalog change propagates to chips automatically. Never hardcode the chip list in markup or JS. Chip label = short name (`Content.DiscoShortName`); circle initials = first 2 letters of the short name (KE → "KE", HAZECO → "HA", AJKED → "AJ"); `data-disco` = company code.
3. **AJKED chip — the one exception.** AJKED is not in `DiscoCatalog.All`, so "render from the catalog" alone yields 12 chips. The 13th chip is rendered from `SiteNav` (the `/ajked-bill` landing) + the existing Content keys `home/disco.ajked.name` ("AJKED"). **Behavior (no backend change): the AJKED chip is a link to `/ajked-bill`, not an in-form selection** — tapping it navigates to the AJKED landing page (exactly what the homepage AJKED card does today). It must look identical to the other chips except that it navigates. Rationale: AJKED has no PITC slug and no checker support; making it selectable in-form would submit a company the backend cannot look up.
   - **Alternative (requires approval, NOT in v4 scope):** add AJKED to `DiscoCatalog` as a non-PITC company (patterned on KE: no `Slug`, `ExternalUrl: "/ajked-bill"`, `Note` explaining AJKED bills are not on PITC) and teach the checker the KE-style note path for it. That is a `Services/` change + `BillController` behavior check, i.e. outside the "UI/CSS only" boundary. If Saad approves it later, the AJKED chip becomes a real in-form selection with a note panel. Until then, option (a) ships.
4. **KE chip behavior:** tapping the KE chip selects `ke` in the hidden select → `syncCompany()` shows `#ke-note`, hides `#pitc-fields`/`#pitc-meta` (verify current behavior in `bill-checker.js` before assuming which blocks hide), swaps the submit label to `data-label-ke` ("Open K-Electric"). The mobile submit for KE must read "Open K-Electric", not "Check Bill".
5. **Desktop A table rows (13):** code + full name + coverage area, in catalog order (LESCO, GEPCO, FESCO, IESCO, MEPCO, HAZECO, PESCO, TESCO, HESCO, SEPCO, K-Electric, QESCO) + AJKED last (matching `SiteNav.DiscoLandings` order, which puts AJKED last). Each row links its code to its landing page; AJKED row links to `/ajked-bill`. Coverage text comes from `Content.DiscoCoverage` / the AJKED Content keys — never hardcoded.
6. **Stale counts (admin action, not code):** `home/hero.trust.4` ("All 12 DISCOs") and `home/trust.1.value` ("12") must be updated to 13 in Admin → Site Content when v4 ships. Add this to the deploy checklist (§11).

---

## 9. File-by-file change list

### 9.1 Edit

| File | Changes |
|---|---|
| `Views/Shared/_Layout.cshtml` | Fonts link → Public Sans + Nunito + Noto Nastaliq Urdu (replace Plus Jakarta Sans/Inter). `theme-color` `#059669` → `#01411c`. Favicon bolt → `#01411c`, single bolt (remove amber). Inline head script: apply stored `iwapda-lang` (`lang`/`dir` on `<html>`) pre-paint. Add `<script src="~/js/i18n.js">` (before `nav.js`). Render `_MobileTabBar` partial after `_SiteFooter`. Keep Tailwind Play CDN (admin views still use utilities — see §5.8; removing it is a separate cleanup, NOT v4). Keep admin strip, OG/meta, robots logic untouched. |
| `Views/Shared/_SiteHeader.cshtml` | Add the EN/UR toggle (new markup, §7.1) in the brand row. Add `data-i18n` attributes to: brand tagline, Home link, 4 menu trigger labels, CTA, mobile title/CTA, skip link, aria-labels. Restyle hooks only — keep `IsActive`/`IsMenuActive`, dropdown/mega structure, drawer, accordions, `ctaHref` logic. Brand mark SVG: remove the amber secondary bolt path (single green bolt on white). |
| `Views/Shared/_MobileTabBar.cshtml` | **NEW.** 4 tabs per §6.4 (Home / My Bills / History / Support), inline SVG icons from the prototype, `data-i18n` labels, `IsActive` logic (reuse the header's helpers or duplicate the 3-line check). `aria-label="App"`. |
| `Views/Shared/_BillChecker.cshtml` | Remove Tailwind utility classes from `<form>` (replace with semantic classes). Add `data-i18n` / `data-i18n-ph` to every chrome string (heading, intro, live pill, mode buttons, labels, hints, placeholders, try-sample, save-ref, KE note, submit, hint, recent label, ref-help link). Add the **chip row** (server-rendered from `DiscoCatalog.All` + AJKED link-chip, §8) between the company field and the number field — visible <1024px only (CSS). Keep ALL ids, names, hidden inputs, `data-msg-*`/`data-label-*`, antiforgery, v3 label remaps, KE note, recent bar. Decide the `.disco-tabs` row per §6.3 item 3 (default: remove). U/R radios: add `data-i18n` to the labels (currently hardcoded). |
| `Views/Shared/_ReferenceGuideModal.cshtml` | Restyle dialog (A: square, green head; B: 22px radius). Add `data-i18n` to mock-bill labels (title/lead/steps/CTA are already Content — add `data-i18n` to them too so they translate). Keep dialog API + ids. Do NOT change sample values. |
| `Views/Shared/_DiscoCard.cshtml` | No markup change expected (CSS-only dual presentation, §6.3 item 4). Add `data-i18n` to "Check bill" / "Learn more" links. Verify the AJKED card in `Index.cshtml` gets the same treatment. |
| `Views/Shared/_SiteFooter.cshtml` | No structural change. Add `data-i18n` to footer quick links + "Top" (footer mission/disclaimer/copyright are Content — add `data-i18n` to the quick links only; mission/disclaimer stay English per §7.2). Restyle via CSS. |
| `Views/Home/Index.cshtml` | Hero: add `data-i18n` to eyebrow/h1 parts/lead/trust chips (translated per §7.2 decision (a) — see note: these keys are Content; the dictionary translates the chrome *labels* only if Saad picks option (b/c); default (a) means these attributes are added but the dictionary has no entries for them yet — implementer: add the attributes, leave dictionary entries out unless the §7.2 decision changes). Trust strip values: no change (admin updates 12→13). Disco hub: add `data-i18n` to heading/lead/filter labels; AJKED card follows `_DiscoCard` treatment. No other structural change. |
| `Views/Home/_HomeSections.cshtml` | No structural change. Add `data-i18n` to section eyebrows/headings/leads/CTAs (same §7.2 caveat). Restyle via CSS. |
| `Views/Bill/Result.cshtml` | Add "View full bill" button (new, `data-i18n`, mobile-only via CSS, smooth-scrolls to `.bill-shell`). Add `data-i18n` to back/print/pay labels/stats/shell/actions. Restyle receipt/table via CSS. **Do not touch the iframe, its `src`, the `postMessage` handler, or the print handler.** |
| `Views/Bill/Ke.cshtml`, `Views/Bill/Missing.cshtml` | Token restyle only (+ remove Tailwind utilities in `Ke.cshtml` if they fight the new CSS; add `data-i18n` to their chrome labels). |
| `Views/SeoPages/Disco.cshtml` | No structural change expected; the embedded `_BillChecker` inherits v4. Add `data-i18n` to its chrome headings/buttons as needed. Note: AJKED landing shows no checker (§8.1) — no change. |
| `Views/SeoPages/*`, `Views/Blog/*`, `Views/Info/*`, `Views/Home/Privacy.cshtml`, `Views/Shared/Components/LatestContent/Default.cshtml` | Token restyle via `site.css` only. Add `data-i18n` only to repeated chrome labels if trivial; page bodies (admin-managed) stay as-is. |
| `wwwroot/css/site.css` | **The bulk of the work.** New v4 token block (§6.1); base = B (mobile-first); `@media (min-width: 1024px)` = A; restyle header/nav/hero/checker/chips/receipt/tab bar/table/cards/sections/footer/result/empty-states/modal in both modes; reconcile/remove conflicting old breakpoints (§6.1); body bottom padding for the fixed tab bar; RTL rules (§7.3); print rules: keep existing `@media print` (bill printing must still work — verify the receipt prints sanely). Remove `--primary #059669` / `--accent #f59e0b` usages; delete the tokens only when zero usages remain. |
| `wwwroot/js/i18n.js` | **NEW.** Dictionary (Urdu only, §4 + §7.2), init (capture live English, apply stored language), toggle handler, `lang`/`dir` switching, placeholder + aria swapping, `localStorage` persistence, History-tab helper hook (or put that in `bill-checker.js` — pick one, not both). |
| `wwwroot/js/bill-checker.js` | Chip → select sync (set value + dispatch `change`; keep `syncCompany()` as the single behavior owner). History-tab behavior (expand `#recent-bar` on `#history` hash / flag). Make submit-label + `data-msg-*` reads dictionary-aware (read the live label at submit time, not a cached English string). **Do not change validation rules, digit sanitisation, localStorage schema, modal logic, or the POST.** |
| `wwwroot/js/nav.js` | Only if needed: tab-bar active state is server-rendered; drawer + dropdowns keep working. Verify the fixed tab bar does not trap focus or overlap the drawer/backdrop (z-index order: dialog > drawer > tab bar). No feature change expected. |
| `wwwroot/js/site.js` | No change (region filter untouched). |

### 9.2 Do NOT touch

- **All of `Controllers/`** (incl. `BillController.Open`, `SeoPagesController.DiscoLanding`), **`Program.cs`**, `appsettings.*`.
- **All of `Services/`** — `ContentDefaults.cs` (no new Content keys), `ContentSettingsService.cs`, `SiteContent.cs`, `DiscoCatalog.cs` (no catalog change in v4 — see §8.2 item 3 alternative), `SiteNav.cs`, `PitcBillService.cs`, `TesseractCaptchaSolver.cs`, `CaptchaImage.cs`, `SeoFilter.cs`, `Slugger.cs`, everything else.
- **Models / ViewModels** (`LookupForm`, `BillCheckerViewModel`, `BillFetchResult`, `DiscoCompany`).
- **Admin views** (`Views/Admin/*`) and admin behavior.
- **Routes/URLs** — no URL changes, no new routes (in particular NO `/history` route).
- **DB / content seeding** (`ContentSeeder.cs`, `SqliteToSqlServerMigrator.cs`, `SqlServerBootstrap.cs`).
- **The PITC iframe** (`Bill/Document`) and anything that fetches bills.
- `Views/Shared/_ServiceSections.cshtml` — dead file, leave alone (do not wire in, do not delete in v4).
- `Views/Shared/_Layout.cshtml.css` — leave alone in v4 (dead scaffold CSS; deletion is a trivial follow-up, not part of the redesign).

---

## 10. Risks & gaps (prototype ↔ live mismatches)

1. **Prototype covers 11 DISCOs; live has 13.** Handled by R-13 (§8). Any implementation that copies the prototype's 11-item lists verbatim FAILS the spec.
2. **Prototype has no K-Electric chip on mobile.** Handled by R-13 item 4. The KE chip must trigger the KE-note path, not a PITC lookup.
3. **AJKED has no checker.** The AJKED chip navigates instead of selecting (§8.2 item 3). If a tester taps AJKED expecting an in-form lookup, that is the specified behavior — record it in the test notes, not as a bug.
4. **Prototype nav (4 flat links) vs live nav (4 dropdown/mega menus + CTA).** The A bar must host the real menus. Risk: mega-menu panel styling under the flat A bar; dropdowns must remain keyboard-accessible (`nav.js` behavior unchanged). Test every menu at 1024px and at 1440px.
5. **Prototype footer (one line) vs live footer (mission + disclaimer + 4 link columns).** Full footer kept, A-styled. Risk: a green footer with long legal text can look heavy — mitigate with generous line-height and the pale `#d9ecdd` text from the prototype.
6. **Prototype hero is static copy; live hero/sections are admin-managed.** Urdu mode leaves hero, sections, FAQs, guides, DISCO descriptions, and footer mission/disclaimer in English (§7.2 decision (a)). This is the largest visible gap vs the prototype's Urdu demo. Do not paper over it — surface it to Saad as the v4.1 option (Urdu Content values).
7. **Nastaliq line-height 2.05 breaks compact controls.** Chips, nav links, tab-bar labels, and buttons will need taller min-heights and wider chips in RTL mode (§7.3). Must be verified by screenshot, not by reasoning.
8. **"Dec 2026" in the reference-guide mock bill** is hardcoded and goes stale in January 2027. v4 does not fix it (out of scope — it is a content staleness issue, not a redesign issue), but the implementer should flag it in the handover: either derive the sample month from the current date or move it to a Content key.
9. **Trust chips on mobile.** B has no trust chips; the spec hides them <1024px. If Saad wants the "Free, forever / No account needed" reassurance on mobile, it belongs in the B sub-line, not as chips — confirm during review, do not re-add chips unilaterally.
10. **History tab has no page.** Specified as scroll-to-checker + expand recents (§6.4). If there are no recents, the tab shows the checker with an empty recents area — acceptable, but the empty state must not look broken.
11. **Tailwind Play CDN stays.** The old emerald/amber Tailwind config (`primary #059669`, `accent #F59E0B`) remains in `_Layout.cshtml` because admin views use utilities. Risk: a future editor reuses `bg-primary`/`text-accent` utilities on public pages and reintroduces the old palette. Mitigation: update the Tailwind config colors to the v4 greens in the same edit (config-only change, no admin impact) and note it in the handover.
12. **Old breakpoints (768/800/960/1080px) vs the new 1024px switch.** A rule that fires at 800px but not 1024px will produce a hybrid layout between 800–1023px. The implementer must audit every existing media query (§6.1); the acceptance test must include 800px, 900px, 1023px, 1024px, and 1280px widths.
13. **The PITC iframe cannot be receipt-styled.** On mobile the receipt is the summary; the full bill is still the PITC document in the iframe below it. "View full bill" scrolls there — it does not restyle it.
14. **Performance/robustness:** three Google Fonts families (Public Sans, Nunito, Noto Nastaliq Urdu) + Tailwind CDN + site.css. Keep `preconnect` hints; Nastaliq is large — load it with `display=swap` (already the pattern) and accept that Urdu mode may show fallback serif briefly on first load.
15. **Reduced motion / print:** keep `@media (prefers-reduced-motion: reduce)` and `@media print` behavior; the receipt's zigzag and the fixed tab bar must not print (hide tab bar in print).

---

## 11. Acceptance checklist (for the implementation + test pass)

- [ ] ≥1024px: page matches Direction A (flag strip, green topbar, uppercase nav with 3px rule, notice, 5fr/7fr grid, square boxes, 13-row table, green footer). No rounded corners, no shadows, no emerald `#059669`, no amber except none.
- [ ] <1024px: page matches Direction B (green header with greeting, overlapping 22px card, 13 chips incl. KE + AJKED, seg control, 58px submit, receipt + zigzag after a check, fixed tab bar). No desktop nav bar.
- [ ] Widths checked: 360px, 480px, 768px, 800px, 900px, 1023px, 1024px, 1280px, 1440px.
- [ ] All 13 DISCOs present in: desktop table, mobile chips, desktop select, hub grid, DISCOs menu. KE chip shows the KE note + "Open K-Electric". AJKED chip navigates to `/ajked-bill`.
- [ ] Real bill check end-to-end on desktop and mobile (LESCO ref `04115111184500` → Nafeesa Khatoon Siddiqui, Rs 1,784) — result renders as A table / B receipt; iframe + print still work.
- [ ] EN/UR toggle: visible in header on desktop and mobile; persists across reloads (localStorage); Urdu mode = full RTL + Nastaliq; numbers/amounts/refs stay LTR; no clipped text in Urdu at 360px and 1280px (screenshots).
- [ ] Admin edit test: change one Content value (e.g. `home/checker.heading`) in Admin → Site Content, verify the new UI shows the edited English text, and toggling to Urdu and back restores the edited English (not the shipped fallback).
- [ ] Admin content untouched: no Content key added/renamed; no fallback English changed; `ContentDefaults.cs` diff is empty.
- [ ] No backend diff: `Controllers/`, `Services/`, models, routes, DB — `git diff --stat` shows only `Views/`, `wwwroot/`, and this spec.
- [ ] Drawer, dropdowns, accordions, region filter, recent searches, Try Sample, U/R toggle, ref-help modal, back-to-top all still work at both breakpoints.
- [ ] Deploy checklist: admin updates `home/hero.trust.4` → "All 13 DISCOs" and `home/trust.1.value` → "13" in Site Content; footer disclaimer company list flagged to Saad (admin copy decision).

---

## Appendix — sources consulted

- Prototype: `~/workspace/your_files/iwapda-bills-ui-prototypes/iwapda-bills-ui-prototypes.html` (759 lines; A + B read in full, C skimmed; prototype JS: tab switcher, `setLang`, `.ur-group`, `.pb-chips`, checker demo submit).
- Repo (HEAD `98b8578`): `Views/Shared/_Layout.cshtml`, `_SiteHeader.cshtml`, `_BillChecker.cshtml`, `_ReferenceGuideModal.cshtml`, `_SiteFooter.cshtml`, `_DiscoCard.cshtml`, `_ServiceSections.cshtml` (dead), `_Layout.cshtml.css` (dead scaffold); `Views/Home/Index.cshtml`, `_HomeSections.cshtml`, `Privacy.cshtml` (listed); `Views/Bill/Result.cshtml`, `Ke.cshtml`, `Missing.cshtml`; `Views/SeoPages/Disco.cshtml` (+ other SeoPages/Blog/Info views listed, not line-read); `Views/_ViewStart.cshtml`; `wwwroot/css/site.css` (2,141 lines, tokens + breakpoints inventoried); `wwwroot/js/bill-checker.js` (438 lines), `nav.js` (288 lines), `site.js` (24 lines); `Services/ContentDefaults.cs` (11 groups, 512 fields), `DiscoCatalog.cs` (12 companies — AJKED absent), `SiteNav.cs` (13 landings — AJKED present, `CompanyCode: null`); `Controllers/SeoPagesController.cs` (`DiscoLanding`, AJKED → `company == null` → no checker).
