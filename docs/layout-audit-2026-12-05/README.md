# Layout audit — 2026-12-05 (after the v4 responsive redesign)

Saad's order (voice call 2026-12-05 ~18:14–18:17 PKT): full test, fix ALL
layout/alignment issues, verify each, then redeploy. The DISCOS mega
dropdown was fixed separately (commit 53c3a83, sibling worker) and is NOT
covered here. All screenshots below were taken against the local app
(`dotnet run`, http://127.0.0.1:5022) with Google Chrome 158 headless +
a small CDP driver (`~/workspace/cdp.mjs`, kept out of the repo).

## Verdict

Every item Saad raised is fixed and verified below. Build: 0 warnings /
0 errors. The real LESCO bill (04115111184500 → Nafeesa Khatoon,
Rs 1,784, due 25 Nov 26, 19 units) still renders end-to-end, desktop and
mobile. No horizontal overflow on any audited page at 1280 / 1440 / 1920 /
390, EN or UR.

## Item 1 — Remove the hero greeting

- **Defect:** homepage hero showed "Assalam-o-Alaikum" above the
  "Free duplicate bill checker" eyebrow. Saad: it does not belong on the
  site.
- **Fix:** deleted `<p class="hero-greeting" data-i18n="greeting">` from
  `Views/Home/Index.cshtml`; removed the `greeting` key from
  `wwwroot/js/i18n.js`; removed both `.hero-greeting` CSS rules from
  `wwwroot/css/site.css` (mobile base + desktop).
- **Verified:** `home-1440-en-after.png`, `home-390-en-after.png` — hero
  starts cleanly at the eyebrow, no leftover gap.

## Item 2 — Homepage cards side by side (desktop)

- **Defect:** in the approved Direction A prototype the "Check Your Bill"
  checker and the "All Electricity Companies" table are TWO CARDS IN ONE
  ROW; the live implementation stacked them vertically.
- **Fix:**
  - Moved the NOTICE out of the shared `_BillChecker.cshtml` partial
    into its two call sites, so it can span the full width:
    `Views/Home/Index.cshtml` (above the split) and
    `Views/SeoPages/Disco.cshtml` (above the checker, visually unchanged
    there).
  - Homepage now renders a `.home-split` grid inside one `.wrap`:
    checker left, companies right, `grid-template-columns:
    minmax(0,5fr) minmax(0,7fr)`, `gap: 28px`, `align-items: start`
    (desktop ≥1024px only; mobile stacks, checker first).
  - CSS in `wwwroot/css/site.css`: base `.home-split-section {
    padding-top: var(--section); }`; desktop `.home-split` grid +
    `.home-split .disco-hub { margin-top: 0; }` +
    `.home-split__checker .bill-tool { margin-top: 0; max-width: none; }`.
- **Verified:** `home-1440-en-after.png` — NOTICE full-width, checker
  LEFT, 13-company table RIGHT, same row, tops aligned. Mobile
  `home-390-en-after.png` stacks correctly (checker, then company cards).

## Item 3 — White bar at the top

- **Defect:** a white strip at the very top of the page, above the green
  header (desktop; Saad's mobile screenshot showed the same).
- **Cause:** `<div class="flag-strip"><i></i><b></b></div>` — the first
  element in `<body>` (`Views/Shared/_Layout.cshtml`). Its desktop CSS
  gave it `height: 6px` with the left 25% near-white (`#e8e8e8`), which
  read as a white bar above the header. (The mobile screenshot Saad sent
  also showed a compact HOME / CHECK BILL / COMPANIES / HELP nav that
  does not exist in this codebase — most likely the prototype artifact he
  had open, not the live site.)
- **Fix:** removed the `<div class="flag-strip">` from `_Layout.cshtml`
  and both `.flag-strip` CSS rules (base + desktop media query).
- **Verified:** `home-1440-en-after.png`, `home-390-en-after.png`,
  `home-1920-en-after.png`, and `crop-top-1440-after.png` (post-fix top
  edge) — green header starts at y=0. (`crop-top-1440.png` /
  `crop-top-390.png` are the pre-fix crops showing the white bar.)
- **Related (found during the audit):** the skip link
  (`.skip-link`, `top: -48px`, height ~53px) left a 5px black sliver
  peeking above the viewport. Fixed by moving it to `top: -100px`
  (still appears at `top: 12px` on `:focus`). Verified by measurement:
  `top=-100, bottom=-47` (fully off-screen).

## Item 4 — Full layout audit (EN)

Pages checked at desktop 1280 / 1440 / 1920 and mobile 390, EN and UR:
homepage, a DISCO page (`/lesco-bill`), a region page
(`/sindh-electricity-bills`), a guide page
(`/guides/how-to-find-an-electricity-reference-number`), and the bill
result page.

- **Horizontal overflow:** `documentElement.scrollWidth == innerWidth`
  on every page/width (1440/1280/1920/390, EN and UR). The only elements
  extending past the viewport are the DISCO filter chips on mobile —
  they live inside an intentional horizontally-scrollable chip strip
  (the page itself does not scroll sideways). In UR the chips extend to
  the left, which is the correct RTL direction for that strip.
- **Nav "Check bill" CTA (Sindh page):** fully visible at 1440, not cut
  off. See `crop-sindh-nav-1440.png` and `region-sindh-1440-en-after.png`.
- **DISCO page:** `disco-1440-en-after.png` / `crop-disco-top-1440.png` —
  NOTICE full-width above the checker, LESCO preselected, no defects.
- **Region page:** `region-sindh-1440-en-after.png`,
  `region-sindh-390-en-after.png` — hero buttons do not overlap,
  companies table/cards clean, cities directory and footer clean.
- **Guide page:** `guide-1440-en-after.png` — clean, no defects.
- **No other defects found** (no overlapping buttons, no clipped text,
  no overflowing elements) on the audited pages.

## Item 5 — Urdu mode

- **Defect:** switching to Urdu left the most visible strings in
  English — hero, checker intro, DISCO hub, filter chips, section
  headings, trust-strip labels, checker hints, "View all".
- **Root cause:** 31 `data-i18n` keys used in the views had no entry in
  the Urdu dictionary (`wwwroot/js/i18n.js`), and the region filter
  chips had no `data-i18n` attribute at all. (The dictionary's header
  comment recorded spec §7.2 decision (a): admin-managed copy is
  intentionally NOT translated. That decision is now overridden for the
  short chrome/headings below — see the updated comment in `i18n.js`.)
- **Fix:** added 43 Urdu entries to the dictionary (hero, trust strip,
  checker intro + hints, DISCO hub + all 7 region filters, reference
  modal lead, homepage section headings/leads, "View all") and added
  `data-i18n` to the region filter chips
  (`Views/Home/Index.cshtml`, key `disco.filter.<slug>`) and to the
  trust-strip labels/values, checker hints, and "View all" links.
  Dictionary coverage is now complete: every `data-i18n` key used in the
  views resolves (the only "missing" keys are the two Razor template
  expressions `nav.menu.@menu.Id` /
  `disco.filter.@region.Key…`, which resolve at runtime).
- **Verified:** `home-1440-ur-after.png` (full RTL, hero / lead / trust /
  notice / checker / companies / filters / section headings / footer
  chrome all Urdu), `home-390-ur-after.png`, `crop-ur-hero-1440.png`,
  `crop-ur-hero-390.png`. No horizontal overflow in UR at 1440 or 390.
- **Deliberately left in English (admin-managed long-form content):**
  the step/tool/charge/FAQ/guide/career bodies, DISCO full names and
  coverage areas, and the footer mission/disclaimer. These are
  ContentSettings lists/long-form text; translating them needs Urdu
  admin content, which is a content decision, not a layout fix. If an
  admin later edits the English hero/section copy in Site Content, the
  matching Urdu entry in `i18n.js` must be updated too (noted in the
  file's header comment).

## Item 6 — Mobile bill view

- **Defect (Saad's screenshot, 390px, live MEPCO bill):** the rendered
  bill was pushed to the RIGHT with a large empty white space on the
  LEFT (~60% empty, bill in the right ~40%); too much scroll; bill not
  in a consistent place.
- **Root cause (in PITC's own served bill HTML, not our markup):** its
  `handleCanvasScaling()` floors the scale at 0.5 and centres the
  794px-wide A4 canvas on the page middle
  (`transformOrigin: 'top center'`), so in a 326px iframe the bill lands
  at x≈199 (right side) with empty space on the left. Its
  `marginBottom = 1123*(scale-1)` assumed a 1123px-tall canvas, but the
  real A4 content is ~3143px tall, so the layout height was wrong too.
- **Fix 1 — fit (`Services/PitcBillService.cs`, `PrepareForDisplay()`
  injected hook):** `fitBill()` recomputes the fit from the real iframe
  width — `scale = min(1.5, clientWidth/794)` (NO floor),
  `transformOrigin: 'top left'`, shell `maxWidth = clientWidth`, and
  `marginBottom = offsetHeight*(scale-1)` using the ACTUAL element
  height. Re-applied via MutationObserver (PITC rewrites the styles),
  window resize, load-time runs, and tab-click re-fits.
- **Fix 2 — height (`reportHeight()`):** the first fix centred the bill
  but the iframe stayed ~4800px tall. Cause: the bill tab's border-box
  keeps its unscaled 3143px height (the negative margin-bottom
  collapses THROUGH the tab), so `scrollHeight` over-reports by ~3000px.
  `reportHeight()` now posts the bottom of `.gbn-app-shell` (whose
  height already accounts for the fit), falling back to
  `body.offsetHeight` / `scrollHeight` when the shell is absent.
- **Verified (390px, real LESCO bill):**
  - Before: `.a4-container` w=397, left=199; `document.scrollWidth`
    596 (overflow); iframe height 4807px; full-page screenshot 27354px
    tall.
  - After: `.a4-container` w=326, left=0; `document.scrollWidth` 326
    (no overflow); scale 0.4106, origin `left top`; iframe height
    **1724px** (= visible content 1691 + 32); full-page screenshot
    3811px tall. `bill-390-en-after.png`, `crop-bill-390.png`,
    `crop-bill-top-390.png` — bill fills the width from x=0, tabs
    ("Bill" / "Tax Certificate") directly above it, "TAX CERTIFICATE
    NOT FOUND!" box directly below, then the page buttons and footer.
  - Desktop (1440px) bill unchanged and correct: scale 1.4207, bill
    fills the 1128px iframe width, iframe height 4827px (the bill is
    scaled UP on desktop, as before).
  - The mobile tab bar appearing mid-page in full-page screenshots is a
    capture artifact of the fixed-position bar, not a defect.

## Test suite

`dotnet test` cannot run via vstest on this VM (known environment
blocker, pre-existing since 2026-12-04: the testhost channel socket gets
egress-proxy garbage). Confirmed twice in this pass: "vstest.console
process failed to connect to testhost process after 90 seconds" and
again after 240 seconds (with `VSTEST_CONNECTION_TIMEOUT=240`) —
"Test Run Aborted" both times. This is NOT a code failure:
`dotnet build` is 0 warnings / 0 errors. The solver code the tests
cover (`TesseractCaptchaSolver`, `CaptchaImage`, `IsCaptchaError`) is
byte-identical in this change — `git diff Services/PitcBillService.cs`
shows only the `PrepareForDisplay` display hook changed — so the
previously proven solver results (5/5 exact reads on the saved samples,
2026-12-04) are unaffected. And the solver was proven live again in
this pass: a fresh lookup with a made-up number (04115111184501)
returned PITC's genuine "not found" in 6.6s, which only happens when a
fresh CAPTCHA is solved correctly (a failed solve returns PITC's
"Invalid CAPTCHA code" instead). The real bill still renders
end-to-end (see Item 6).

## Files changed (this commit)

- `Views/Home/Index.cshtml` — greeting removed; homepage split layout;
  trust-strip + filter-chip `data-i18n`.
- `Views/SeoPages/Disco.cshtml` — NOTICE above the checker (moved out
  of the partial).
- `Views/Shared/_BillChecker.cshtml` — NOTICE removed from the partial;
  checker hints `data-i18n`.
- `Views/Shared/_Layout.cshtml` — flag strip removed.
- `Views/Shared/Components/LatestContent/Default.cshtml` — "View all"
  `data-i18n`.
- `wwwroot/css/site.css` — hero-greeting + flag-strip rules removed;
  `.home-split` rules; skip link fully off-screen.
- `wwwroot/js/i18n.js` — greeting key removed; 43 Urdu entries added;
  header comment updated.
- `Services/PitcBillService.cs` — `fitBill()` + `visibleHeight()` in
  the injected display hook.
- `docs/layout-audit-2026-12-05/` — this file + all screenshots above.
