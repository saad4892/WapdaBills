# Design audit v2 — iWAPDA Bills (head `95ba080`, v1 redesign)

- **Date:** 2026-12-04. **Scope:** full-site visual audit of the v1 redesign, foundation for redesign v2.
- **Repo:** `~/workspace/wapda-bills/`, branch `main`, head `95ba080` ("Premium redesign: iWAPDA Bills full-site visual overhaul"), working tree clean at audit time.
- **Method:** local run reused as found — `dotnet run` already serving `http://127.0.0.1:5022` (homepage 200, verified before screenshotting; not restarted, not deployed anywhere). All 36 `.cshtml` views, `wwwroot/css/site.css` (1,689 lines), `wwwroot/js/site.js` + `nav.js` read in full. Renders checked two ways:
  1. **72 full-page screenshots** in `docs/screenshots-v2-audit/` — 12 pages × 6 widths (1440, 1366, 768, 375, 390, 430), headless Chrome (`--headless=new --screenshot`, tall window so the whole page is captured in one image). Pages: `home` (`/`), `lesco` (`/lesco-bill`), `punjab` (`/punjab-electricity-bills`), `missing` (`/bill/result?company=xx&number=1&by=refno` — invalid company, so the Missing empty state renders immediately), `guide-article` (`/guides/how-to-find-an-electricity-reference-number`), `guides` (`/guides`), `faqs` (`/faqs`), `contact` (`/contact-us`), `privacy` (`/privacy-policy`), `admin-login` (`/admin/login`), `calculator` (`/bill-calculator`), `find-number` (`/how-to-check-bill`). Every page returned HTTP 200 (checked with curl first). Note: the tall-window captures leave blank paper-coloured space below short pages (e.g. `lesco`, `missing`, `calculator`) — that trailing blank is a capture artefact, not a site issue.
  2. **CDP measurements** (Chrome DevTools Protocol, `websocket-client`): computed styles for the step-number badge, placeholder-text measurement, header fit at 1440/1366, and a horizontal-overflow sweep of all 12 pages × 6 widths (72 checks).
- **Not inspected:** a real bill-result page (needs a valid reference number; none available — see §9), the K-Electric explainer (`Views/Bill/Ke.cshtml`, only reachable via POST from the checker; `GET /bill/ke` is 404), the signed-in admin desk (`/admin`, `/admin/guides`, `/admin/careers`, `/admin/seo` — login cannot succeed with the shipped config, see `docs/admin-editability-audit.md` §5), and interactive states (open mega-menu, mobile drawer, ref-help modal, FAQ open state) — headless static captures only. All 6 widths were captured for every page; 1440/768/375 were read in full, 1366 was spot-checked (header crop) + measured via CDP, 390/430 were verified via the overflow sweep and spot-checked against 375 (identical layout, no width-specific breakage found).

## 0. The step-number badge bug (P0 — verified, with numbers)

User-reported, reproduced in render at every width (`home-*.png`, how-it-works band).

- **What you see:** the four `.step-num` circles in `Views/Home/_HomeSections.cshtml:10,15,20,25` render as solid dark discs with no readable digit. Zoomed crop (`/tmp/crops/home-howsteps3.png`, from `home-1440.png`) shows each digit as a tiny dark smudge tucked into the **top-left** of its circle.
- **Mechanism (CSS specificity, `wwwroot/css/site.css`):**
  - `.step-num` (L1043–1058) intends `display: grid; place-items: center; background: var(--navy-900); color: #fff;` (plus per-step colours L1059–1061: step 2 blue, step 3 teal `#0e7490`, step 4 green).
  - `.how-steps span` (L1063) — specificity (0,1,1) — **beats** `.step-num` (0,1,0) and forces `display: block; color: var(--ink-soft); font-size: 14.5px;` onto the badge, because the badge is a `<span>` inside `.how-steps`. `.steps span` (L1340) does the same for any other `.steps` context.
  - So the digit is rendered as a left-aligned, top-aligned, dark-grey (`#4d6478`) inline run inside a dark circle — invisible at normal zoom.
- **CDP-measured proof (1440px, first badge):** computed `display: block` (not `grid`), computed `color: rgb(77, 100, 120)` (ink-soft, not white), `background: rgb(7, 29, 51)` (navy). Badge box 52×52 at (154, 2718); digit text box 8×16 at (158, 2725) — offset (+4, +7) from the circle's top-left corner instead of centred. Text content is `"1"`.
- **Compounding issues in the same component:** the step items are also white cards (`.steps li`, L1333–1339: background `#fff`, border, radius 18px, padding 18px 20px), so the "timeline" connector line `.how-steps::before` (L1032–1041, blue→cyan→green gradient, `opacity: 0.35`) is mostly hidden behind the cards and only peeks out in the 20px gaps between them; at ≤1080px it is `display: none` (L1606–1612). The four badge colours (navy/blue/teal/green) are four different hues for one sequence — no system. Step-card titles wrap unevenly ("Locate your reference number" wraps to 2 lines, the other three are 1 line), so description text starts at different heights across the row (`home-1440.png`, how-it-works band; also visible at 768px 2×2 and 375px stacked).
- **Fix direction for v2:** give the badge its own element/class that no descendant `span` rule can catch (e.g. a dedicated class with higher specificity or a non-`span` element), one badge colour, and either a real timeline or cards — not both at once.

## 1. Global / cross-page findings

### 1.1 Container widths — header, footer and content do not share an edge
- Content: `--wrap: min(1160px, calc(100% - 40px))` (`site.css:51`).
- Header inner: `min(1200px, calc(100% - 32px))` (`site.css:405–413`); footer inner: same 1200px/32px (`site.css:663`). So the header brand/CTA and the footer columns sit **20px wider on each side** than every page's content column. Visible when scrolling: the header's right "Check bill" button and the footer's right column overhang the content edge by 20px (`home-1440.png` header vs bill-tool card).
- Article pages use yet another width: `.article { width: min(780px, calc(100% - 40px)) }` (`site.css:1317`); FAQ lists are capped at 820px (`site.css:1140`); `.admin-card` at 860px (`site.css:1533`); `.login-shell` at 460px (`site.css:1573`); `.empty-state` at 640px (`site.css:1291`); `.legal-prose` at 72ch (`site.css:1460`). Six different content widths across the site, none documented.

### 1.2 Section spacing is ad hoc
Section top margins: `.service-band` 56px (`:329`), `.disco-hub` 56px (`:919`), `.how-band` 64px + 44/48px padding (`:1017`), `.tools-band` 64px (`:1066`), `.charges-band` 64px (`:1110`), `.home-faqs` 64px (`:1139`), `.home-stories` 64px 0 8px (`:1180`), `.region-hub__section` 40px (`:1402`), `.office-region` 36px (`:1356`), `.seo-related` 32px 0 12px (`:1365`), `.legal-section + .legal-section` 32px (`:1462`), `.page-intro` padding 44px 0 8px (`:322`) vs `.region-band .page-intro` 52px 0 40px (`:1395`) vs `.article` padding 44px 0 16px (`:1317`). Footer `margin-top: 72px` (`:658`). No spacing scale is actually followed — 32/36/40/44/48/52/56/64/72 all appear as section gaps.

### 1.3 Typography — four H1 sizes, three lead sizes, flat H2s
- H1: hero `clamp(36px, 5.4vw, 60px)` (`:801`), `.page-intro h1` `clamp(32px, 4.4vw, 46px)` (`:323`), `.article h1` `clamp(30px, 4.4vw, 44px)` (`:1318`), `.result-hero h1` `clamp(28px, 4vw, 40px)` (`:1202`), `.empty-state h1` `clamp(26px, 3.4vw, 34px)` (`:1310`), `.login-card h1` 26px (`:1582`). All also capped by `max-width: 20ch` (page-intro/article) or `18ch` (hero, `:801`) or `22ch` (result), so long titles wrap mid-phrase: "Punjab Electricity Bills / Online Check & / Distribution Companies" (`punjab-1440.png`), "Frequently asked / questions" (`faqs-1440.png`), "Find the reference / number on your bill" (`find-number-1440.png`).
- H2: `.section-head h2` `clamp(26px, 3vw, 34px)` (`:129`), `.story-head h2` `clamp(24px, 2.8vw, 32px)` (`:330`), `.charges-intro h2` same (`:1113`), `.seo-related h2` / `.office-region h2` 24px (`:1366`, `:1357`), `.legal-prose h2` 22px (`:1461`), `.article-body h2` 24px (`:1322`). On legal pages the H2 (22px) is barely larger than body text (16px/1.7) — flat hierarchy (`privacy-1440.png`).
- Leads: hero lead `clamp(16px, 1.6vw, 18px)` (`:813`), `.page-intro > p` 17px (`:324`), `.section-lead` inherits 16px (`:130`). Body copy is 16px/1.6, article body 17px/1.75 (`:1321`), legal prose 16px/1.7, `.article-body p` uses a hardcoded `#33465c` (`:1323`) instead of the `--ink-soft` token used everywhere else.
- Eyebrow style is consistent (12px, 800, 0.14em, uppercase, blue) but the eyebrow *words* vary arbitrarily per page ("Four steps", "Tools & calculators", "Know your bill", "Answers", "Guides & support", "Calculators & utilities", "Legal & policy", "Find number", "Offices", "Resources", "Careers", "FAQs", "DISCO bill checker", "Regional electricity bills", "Bill").

### 1.4 Buttons — four visual styles, five heights, two widths
- Styles: `.btn-gold` = blue gradient + blue glow shadow (`:179–185` — note the class name still says "gold" from the old theme); `.btn-dark` = flat navy (`:186`); `.btn-ghost` = white + grey border (`:187`); `.btn-light` = translucent white on dark (`:188–192`). All four appear on the same pages (home hero uses gold + light; region cards use ghost + gold side by side).
- Heights: base `.btn` min-height 48px (`:161`); header CTA 44px (`:416`); hero CTAs 52px (`.hero-ctas .btn-light`, `:819`); `.bill-submit` 56px (`:873`); result-bar button 42px (`:1198`); region-card buttons 48px (`:1421`); filter chips 42px (`:921`); disco foot links 50px (`:987`).
- Widths: most buttons are auto-width, but flex-column contexts stretch them full-width — contact "Send message" spans the whole form (`contact-1440.png`, `.contact-form` is `flex-direction: column`, `site.css:1504`, so the button stretches), login "Sign in" is `width: 100%` (`:1585`), mobile "Check Bill" is `width: 100%` (`:1630`). Same primary action, three different widths depending on which container it sits in.
- `.btn:hover { transform: translateY(-1px) }` (`:172`) plus per-card hover lifts (see §7) — hover motion everywhere, no reduced-motion consideration beyond the global media query.

### 1.5 Cards — everything is a card, with five radii
- Radii in use: `--r-sm: 10px`, `--r-md: 14px`, `--r-lg: 18px`, `--r-xl: 24px` (`:42–45`) **plus** hardcoded 12px (inputs' focus ring context, `.mega-link`, `.nav-toggle`, `.charge-icon`), 13px (`.mark`, `.tool-icon`), 15px (`.disco-mono`), 22px (`.empty-state__icon`), 999px (pills/chips/city links). The same card family renders at 24px (bill-tool, result-hero, empty-state, page-card, login-card, bill-shell), 18px (disco-card, tool-card, story-card, region-disco-card, contact cards, admin-stat) and 14px (faq, result-stat, admin-row).
- Shadows: `--shadow-sm`, `--shadow`, `--shadow-lg`, `--shadow-blue` (`:46–49`) + per-component hover shadows; `.bill-tool` and `.login-card` use `--shadow-lg` while sibling cards use `--shadow-sm`.
- Every section on the home page is a card or a row of cards: bill-tool card, trust-strip cells, 13 disco-cards, 4 how-step cards, 3 tool-cards, 6 charge rows, 5 FAQ cards, 3 guide cards, 3 career cards. Same on every other page (see §7).

### 1.6 Icons / badges — four different square-badge sizes
- `.mark` (brand bolt) 42px, radius 13px (`:380`); `.disco-mono` 52px, radius 15px (`:969`); `.tool-icon` 46px, radius 13px (`:1098`); `.charge-icon` 44px, radius 12px (`:1124`); `.empty-state__icon` 72px, radius 22px (`:1301`); `.step-num` 52px circle (`:1043`). Six badge treatments for the same job (a coloured square/circle with a letter or glyph). The disco letters are single characters (`L`, `G`, `F`…) in 12 different accent colours (`Services/DiscoCatalog.cs:49–160`, incl. purple `#6d28d9` for TESCO) — the only place per-company colour appears, and it changes the card's top border, letter tile and hover border at once.

### 1.7 Header / footer / nav inconsistencies
- No visible active state on DISCO, region, guide or tool pages: `_SiteHeader.cshtml:36` only marks `/` active, and `IsActive()` is only applied to links *inside* the (closed) dropdown panels — the top-level triggers (`DISCOs`, `By Region`, …) never show active. Verified in `lesco-1440.png`, `punjab-1440.png`, `calculator-1440.png`: no nav item is highlighted. Only the home page shows an active link (blue underline + `box-shadow: inset 0 -2px 0` + `border-radius: 12px 12px 0 0`, `site.css:448` — a radius that only makes sense with the underline).
- Brand tagline is three different strings: header "Pakistan electricity lookup" (`_SiteHeader.cshtml:20`), footer "Free public utility helper for DISCO duplicate bills" (`_SiteFooter.cshtml:12`), login card "Admin desk" (`Views/Admin/Login.cshtml:16`). Footer mission paragraph (`_SiteFooter.cshtml:15–17`) repeats the same sentence a third time in slightly different words.
- Brand name itself is inconsistent: UI brand is "iWAPDA Bills" (header, footer, login, `_Layout.cshtml:6,19` fallback) while every page `<title>` and all legal copy say "WAPDA Bills" (see `docs/admin-editability-audit.md` §4).
- Mobile footer (≤767px) turns the 4 link columns into collapsed accordions (`site.css:1655–1662`); tablet 768–960px shows a 2×2 footer grid (`:1651–1653`); desktop 4 columns. The accordion trigger rows have a `+` icon and a bottom border; the desktop column titles are plain uppercase text — two different footer designs by breakpoint, verified in `home-375.png` vs `home-768.png` vs `home-1440.png`.
- `.site-header` is sticky with `backdrop-filter: blur(12px)` over `rgba(255,255,255,0.9)` (`:393–401`) — glassmorphism; the mobile drawer backdrop also blurs (`:550`).
- Dead header/footer-adjacent CSS: `_Layout.cshtml.css` is the untouched ASP.NET template stylesheet (`.navbar-brand`, `.btn-primary #1b6ec2`, `.footer { position: absolute; bottom: 0 }`…) — never loaded by `_Layout.cshtml`, which only loads `site.css`.
- `.admin-strip` (signed-in bar, `_Layout.cshtml:31–46`) could not be rendered — see §9.

## 2. Home (`/`) — `home-*.png`, `Views/Home/Index.cshtml`, `Views/Home/_HomeSections.cshtml`

- **Bill-tool placeholder truncates at desktop.** The number input placeholder "Enter 14-Digit Reference Number or 10-Digit Consumer ID" (`Index.cshtml:128`) measures 548px at 16px/600 but the field only has 508px available at 1440px (CDP-measured), so it renders as "Enter 14-Digit Reference Number or 10-Digit Consumer I…" (`home-1440.png`, `home-1366.png` crop). At 768px it fits; at 375px it is far worse ("Enter 14-Digit Reference Nu…", `home-375.png`). The grid gives the number column `minmax(280px, 1.6fr)` (`site.css:854–866`) — too narrow for its own placeholder.
- **Hero H1 gradient breaks mid-phrase.** "Check your *electricity bill* online in seconds" — the gradient span (`Index.cshtml:38`, `.grad` `site.css:807–812`) wraps so "electricity" ends line 1 and "bill" starts line 2 in a lighter blue; the gradient reads as two separate coloured words rather than one phrase (`home-1440.png`, `home-1366.png`, `home-375.png`).
- **Hero is tall and mostly empty.** `.home-hero { padding: 64px 0 118px }` (`:799`); the bill-tool then overlaps it by −72px (`:841`). The bottom ~46px of navy plus the dot pattern is dead space between the trust row and the card.
- **"● Live" pill wraps oddly.** On desktop it sits top-right of the bill-tool head (`Index.cshtml:78`); at 375px the head wraps and the pill drops below the intro paragraph, left-aligned, looking like a stray tag (`home-375.png`).
- **Trust strip:** 4 cells, but cell text wraps to 2–3 lines at uneven lengths ("Regions — Punjab, Sindh, KPK, Balochistan & Islamabad" vs "Rs 0"); the strip is a 1px-gap grid on a `--line` background (`:905–911`), so the dividers are hairlines while every other divider on the page is a border — inconsistent divider treatment.
- **DISCO hub: 13 cards in a 3-column grid = orphan last row.** 12 DISCOs + AJKED (`Index.cshtml:193–229`) leaves a single AJKED card alone on row 5 (`home-1440.png`); at 768px (2-col) the orphan is again alone on the last row; at 375px it is the last of 13 stacked cards. The AJKED card is also the only one with a single footer link ("Learn more →" spanning full width, `Index.cshtml:225–227`) while the other 12 have two ("Check bill" + "Learn more").
- **Filter chips wrap to 2 rows at 768px and 3 rows at 375px** ("All regions / Punjab / Islamabad / Khyber Pakhtunkhwa / Sindh / Balochistan / Kashmir & GB", `Index.cshtml:185–192`) — the row has no bottom margin rhythm with the grid below.
- **Tools band: the feature card leaves a void.** `.tool-card--feature` spans 2 grid rows (`:1085`, `grid-row: span 2`, min-height 260px) while the other two cards occupy row 1 only, so row 2, columns 2–3 is empty white space below "Peak Hours" and "Tariff" (`home-1440.png`; CDP: feature card 273px tall vs 219px for the other two). At ≤960px the feature card becomes a full-width dark banner (`:1614–1638`) and the void disappears — so the desktop layout is the broken one.
- **Charges band: sticky intro leaves a void.** `.charges-intro { position: sticky; top: 92px }` (`:1112`) with only a heading, 3-line lead and one ghost button; in a full-page render the left column is empty for ~600px while the 6 charge rows run down the right (`home-1440.png`, `/tmp/crops/home-tools2.png`). On scroll it sticks, but the static composition is unbalanced.
- **FAQ list is 820px in an 1160px wrap** (`:1140`): the 5 home FAQs end ~340px short of the right edge on desktop (`home-1440.png`); the "All questions" ghost button sits under the narrow column. Same on `/faqs` (§5).
- **"Guides" / "Careers" story-heads wrap badly at ≤800px:** `.story-head` becomes `flex-direction: column` (`:1639–1649`), so "View all" drops *under* the H2, left-aligned, instead of staying right-aligned (`home-768.png`, `home-375.png`).
- **Two empty ad slots** (`Index.cshtml:176,233`, `.ad-slot { min-height: 24px; margin: 28px 0 }`, `:355`) insert 28px gaps with no content on every home render.
- **Step-number bug** — see §0.

## 3. DISCO landing (`/lesco-bill`) — `lesco-*.png`, `Views/SeoPages/Disco.cshtml`

- **The page is nearly empty.** Content is: eyebrow, H1, one fragment sentence, one "Coverage:" line, 2 buttons, "Related DISCOs" (6 plain links). Total content height ~600px at 1440px; the footer follows immediately. No checker form is embedded, no guide text, no FAQs — the highest-traffic landing template in the site has the least content.
- **Duplicated coverage line.** `Disco.cshtml:11` prints "`FullName`. `Description`." ("Lahore Electric Supply Company. Lahore, Sheikhupura, Kasur, Okara.") and `:14` prints "Coverage: Lahore, Kasur, Sheikhupura, Nankana Sahib, Okara" — the same city list twice, with different contents (Nankana Sahib appears only in the second). Reads as a copy error.
- **Related DISCOs is a bare 2-column link list** (`.seo-link-list`, `:1367`) with 44px rows and no card, icon or description — visually weightless next to the rest of the site.
- **No nav active state** (see §1.7); the DISCOs mega-menu trigger does not indicate the current DISCO.

## 4. Region hub (`/punjab-electricity-bills`) — `punjab-*.png`, `Views/SeoPages/Region.cshtml`

- **Region hero H1 wraps to 3 lines** ("Punjab Electricity Bills / Online Check & / Distribution Companies", `RegionalHubContent.cs:159`) at 46px — the longest H1 on the site, inside a dark band with 52px top padding (`:1395`).
- **5 DISCO cards in a 2-column grid = orphan MEPCO card** alone on row 3 (`punjab-1440.png`); at 375px the two buttons per card stack vertically (ghost "LESCO page" above gold "Check bill", `site.css:1664–1678`), so each card is ~230px tall and the page becomes a long run of 10 full-width buttons.
- **Card heights vary within a row** (FESCO's coverage wraps to 3 lines, IESCO's to 2) — the foot buttons align via flex, but the body text blocks are ragged.
- **City directory is a ~30-pill ragged cloud** (`.city-directory`, `Region.cshtml:73–83`): at 1440px it wraps to 5 uneven rows; at 375px it becomes ~20 rows of 1–2 pills each, dominating the page (`punjab-375.png`).
- **"Helplines, outages & load shedding" card** (`.region-guide`, `Region.cshtml:100–114`) is a white card with 3 bullets and 2 ghost buttons — the only card on the page with that padding (24px) and the only section whose heading sits inside a card rather than above it.
- **"Other regional portals"** is the same bare 2-column link list as §3, with 4 links split 2/2.
- **Kashmir & GB hub** (`/kashmir-gb-electricity-bills`) renders the empty-state branch (`Region.cshtml:87–98`) — not screenshotted separately; same template, different branch.

## 5. FAQ (`/faqs`) and home FAQs — `faqs-*.png`, `Views/Info/Faqs.cshtml`

- **820px list in a 1160px wrap** (`site.css:1140`): ~340px of empty paper on the right at 1440px and 1366px (`faqs-1440.png`). The H1 wraps to 2 lines ("Frequently asked / questions") because of the 20ch cap (`:323`).
- **FAQ cards are tall and empty when closed:** each `summary` is min-height 56px with a 28px "+" circle (`:1147–1175`); the 8 questions are single lines, so the page is 8 near-identical white bars. The "+" affordance is a circle with a "+" glyph, while the footer accordion uses a CSS plus/cross icon and the mobile nav uses another — three different expand icons.
- **Home FAQs duplicate the pattern** with only 5 items and a different question set (`SiteContent.HomeFaqs` vs `SiteContent.Faqs`) — two FAQ sources, two lists, same heading text "Frequently asked questions" in two places.

## 6. Guide article (`/guides/...`) and guides index — `guide-article-*.png`, `guides-*.png`

- **Article column is 780px centred in a 1160px wrap** (`:1317`): ~190px margins each side at 1440px, and the body is only ~10 short paragraphs (`guide-article-1440.png`). No cover image (none seeded), no related guides, no table of contents, no author/date block beyond a single pill ("3 DECEMBER 2026").
- **"All guides" back link is plain blue text** (`Views/Blog/Detail.cshtml:16`), while every other back link on the site is a button or a `.back` link with an arrow — inconsistent back-navigation treatment.
- **Guides index: 4 cards in a 3-column grid = orphan 4th card** alone on row 2 (`guides-1440.png`). Card 1's title wraps to 2 lines, the others to 1 — title/excerpt baselines differ across the row.
- **Date pills** (`Blog/Index.cshtml:21`, `pill--blue`) show "3 DEC 2026" — the seeded `PublishedAt` dates; the pill is the only metadata on the card, and its uppercase 11px text is smaller than the card body.
- **Article H2s (24px) vs body (17px)** — flat hierarchy; the first body paragraph duplicates the card excerpt verbatim.

## 7. Bill result / Missing / K-Electric — `missing-*.png`, `Views/Bill/Result.cshtml`, `Missing.cshtml`, `Ke.cshtml`

- **Missing (empty state) renders correctly but is a small island:** a 640px card centred with 56px top/bottom margins (`:1291`) on an otherwise empty page (`missing-1440.png`, `missing-375.png`). The "!" icon is a blue rounded square (72px, radius 22px) — a different icon treatment from the step badges, disco letters and tool icons (§1.6).
- **Result page could not be rendered** (no valid reference number; see §9), but the source shows the same dark-band + gradient-text pattern as the hero: `.result-hero` (`:1186`) reuses the navy gradient + cyan radial glow, and `.amt--main` uses gradient text (`:1220–1225`). The result-stats are a 3-column card grid (`:1228`) — a fourth 3-column card grid on the site. The bill iframe is `min-height: 920px` (`:1282`), so a successful result is a very tall page with the official bill inside a card.
- **Ke.cshtml and Result.cshtml use different button sets for the same "go back" job** (Ke: gold + dark + ghost; Missing: gold + ghost; Result: text `.back` + light "Print bill").

## 8. Contact (`/contact-us`) and legal pages — `contact-*.png`, `privacy-*.png`

### Contact — P0 content issue, visible in the render
- **Both email addresses are `privacy@example.com`** (`Contact.cshtml:21,23`, from `appsettings.json` `Contact:PublicEmail`/`PrivacyEmail`) — the "Privacy & legal email" and "General email" rows show the *same* placeholder address.
- **A developer TODO is rendered live on the public page:** "Replace example.com addresses in site configuration before going live." (`Contact.cshtml:24`, `contact-1440.png` and `contact-375.png`).
- **Unbalanced 2-column grid:** the aside card (`.contact-aside`) ends ~40% down while the form card (`.contact-form-wrap`) runs the full height (`contact-1440.png`); at ≤960px they stack (`.contact-grid`, `site.css:1482`, media query `:1614–1638`) and the imbalance disappears.
- **Legal nav placement is inconsistent:** Contact puts the legal links as a full-width vertical list *below* the grid (`Contact.cshtml:63`, `_LegalNav.cshtml`), while About/Privacy/Terms/Disclaimer put the same links in a sticky right-hand rail (`Views/SeoPages/About.cshtml:7–10`, etc.). At 375px the bottom list becomes a wrapping row of links with the active one highlighted (`contact-375.png`).
- **"Last updated: October 20, 2026" appears on the Contact page** (`_LegalHeader.cshtml:4`, `LegalContent.LastUpdated`) — a legal date on a non-legal page.

### Legal pages (About / Privacy / Terms / Disclaimer)
- **Dead gutter in the 2-column layout:** `.legal-layout { grid-template-columns: minmax(0, 1fr) 260px; gap: 48px }` (`:1454`) with `.legal-prose { max-width: 72ch }` (`:1460`) — the prose ends ~150px before the rail starts, leaving a visible empty gutter between text and rail (`privacy-1440.png`).
- **Rail is sticky** (`:1455`, `top: 92px`) but only ~250px tall on a page of ~1400px — it floats in white space for most of the scroll.
- **"Legal pages" rail heading is 13px uppercase** while the prose H1 is 46px — the rail looks detached from the page.

## 9. Admin login (`/admin/login`) — `admin-login-*.png`

- **Two brands on one page:** the public header brand plus a second brand inside the login card (`Views/Admin/Login.cshtml:8–18`, "iWAPDA Bills / Admin desk") — the card brand duplicates the header 40px below it.
- **Full-width gradient "Sign in" button** (`:1585`) vs auto-width buttons elsewhere; inputs are 56px like the bill checker, but the card padding is 32px 30px (`:1574`) vs 28px on `.page-card` (`:315`) and 26px 28px on `.admin-hero` (`:1506`).
- **The public header, nav and footer all render on the login page** (including the "Check bill" CTA) — admin chrome is not separated from public chrome.
- **Admin desk itself was not renderable** (see `docs/admin-editability-audit.md` §5): `Admin:Password` ships empty in `appsettings.json`, so the login cannot succeed locally; the desk, guides/careers lists and SEO screen are therefore unaudited visually. Their CSS (`.admin-hero` gradient `:1506`, `.admin-stats` 3-col grid `:1517`, `.admin-row` `:1545`) repeats the same card/gradient patterns.

## 10. Tool pages (`/bill-calculator`, `/peak-hours-guide`, `/unit-rates-tariff`) — `calculator-*.png`

- **The "Bill Estimator" is not a calculator.** `/bill-calculator` (`SeoPagesController.cs:98–106`, `Views/SeoPages/Tool.cshtml`) has no inputs, no units field, no result — just one paragraph ("Enter your units on the official company portal after estimating…") + 2 buttons + "Jump to a DISCO" (8 links). The nav promises "Electricity Bill Estimator", the footer "Bill Estimator Calculator", the home card "Bill Estimator / Calculator", the page H1 "Bill Estimator" — four names for a page that estimates nothing. Same stub pattern for Peak Hours ("Peak Hours Timing" heading vs "Peak Hours Timing Chart" in nav) and Tariff ("Unit Rates & Tariff" vs "Per Unit Electricity Tariff"). `calculator-1440.png` is ~500px of content on a full page.
- **Tool H1s are the smallest on the site** (46px page-intro) with a 1-line body — the pages read as placeholders, not tools.

## 11. Find number (`/how-to-check-bill`) — `find-number-*.png`

- **Steps render as a vertical stack of 4 full-width cards** (`Views/Info/FindNumber.cshtml:8–25`, `.steps:not(.how-steps)` flex column, `site.css:1331`). The "01"–"04" pills sit top-right of each card (`:1344–1355`) — small, detached from the title, and visually unrelated to the how-it-works numbered circles on the home page. Two different step-number treatments for the same 4 steps.
- **H1 wraps mid-phrase** ("Find the reference / number on your bill", 20ch cap).
- Note: `.steps-grid` (`:1332`, `display: grid; 3 columns`) is defeated by `.steps:not(.how-steps)` (specificity (0,2,0) vs (0,1,0)) — but it is only used by the dead `_ServiceSections.cshtml` partial (never rendered; see §12), so this is dead-code-only, not a live-page bug.

## 12. Mobile / tablet (768, 375, 390, 430)

- **No horizontal overflow anywhere.** CDP sweep: `documentElement.scrollWidth` ≤ `innerWidth` on all 12 pages × 6 widths (desktop 1425 vs 1440 — 15px is the scrollbar; mobile 375/390/430 exactly equal). The only elements extending past the viewport are the hidden off-canvas mobile drawer (`translateX(100%)`, `site.css:545+`) — by design, not a bug.
- **375px home** (`home-375.png`): header shows brand without tagline (`.brand small` hidden ≤640px, `:1664–1678`); hero CTAs stack full-width; trust items wrap 2×2; bill-tool stacks (company → hint → number → meta → action, `:1614–1638`); the number placeholder is at its worst ("Enter 14-Digit Reference Nu…"); DISCO cards stack 1-column; how-steps stack; tools stack (feature card first, min-height 220px); charges intro stacks above the list; "Guides"/"Careers" story-heads stack with "View all" under the H2; footer becomes 4 collapsed accordions. No overlap, no clipped text — the responsive system works; the issues are the same ones as desktop, compressed.
- **768px home** (`home-768.png`): hamburger replaces the nav at ≤960px; bill-tool is single-column (placeholder now fits); DISCO grid is 2-col with the AJKED orphan again; how-steps 2×2 with the connector line correctly hidden; footer is a 2×2 grid. The step-number bug is visible here too (solid dark circles).
- **1366px** (`home-1366.png` top crop + CDP): header fits (brand 205px + nav 618px + CTA 132px = 987px incl. gaps < 1200px inner); hero identical to 1440px. No 1366-specific breakage.
- **390/430px:** identical to 375px (same breakpoints); verified by sweep + spot check, no width-specific issues.
- **Region cards at ≤640px** stack their two buttons vertically (`:1664–1678`), making each card ~230px tall (`punjab-375.png`) — usable but very long.
- **Contact at 375px** (`contact-375.png`): aside stacks above the form; legal nav becomes a wrapping row; "Send message" full-width. Clean, apart from the placeholder-email content issue (§8).

## 13. AI-template tells (v1 redesign) — inventory

Every item below is present in the shipped CSS/views; line numbers are `wwwroot/css/site.css` unless noted.

| # | Tell | Where |
|---|---|---|
| 1 | Navy→blue linear-gradient backgrounds on hero, region band, result hero, admin hero, footer, feature tool-card, brand mark, primary buttons | `:179, :387, :660, :779–786, :1085–1089, :1186–1195, :1387–1392, :1506–1511` (20 `gradient()` occurrences in the file) |
| 2 | Gradient text (cyan→blue→lavender H1 span; white→cyan result amount) | `:807–812, :1220–1225`; `Views/Home/Index.cshtml:38` |
| 3 | Radial "glow" blobs (cyan/blue, 2 per hero band, 1 per result/region/feature card) | `:783–785, :1088, :1194, :1391` |
| 4 | Dot-grid pattern overlay on the hero (`radial-gradient` 1px dots, 26px grid, masked fade) | `:788–797` |
| 5 | Glassmorphism (sticky header `blur(12px)` + translucent white; translucent `.btn-light`; translucent footer disclaimer; translucent feature-card icon) | `:393–401, :188–192, :677, :1107` |
| 6 | Glowing primary button (`box-shadow: 0 10px 24px rgba(37,99,235,.32)`, stronger on hover) | `:49, :179–185`; `.mark` glow `:380–391` |
| 7 | Excessive rounded cards — everything at 14/18/24px radius, pills at 999px | §1.5 |
| 8 | Every section inside a separate card (home: 9 card groups; all inner pages: card grids or a card shell) | §1.5, §2, §4–§8 |
| 9 | Random decorative icons: bolt SVGs in hero trust chips, letter tiles, "FPA/NJ/ED/TV/GST/QTR" abbreviation chips, "+" circles, "● Live" dot (`Views/Home/Index.cshtml:78`) | `Index.cshtml:46–63`; `_HomeSections.cshtml:42–64,79–121` |
| 10 | Oversized headings (60px hero, 46px page H1s) with `max-width: 20ch` wraps | §1.3 |
| 11 | Repetitive 3-column card layouts: disco-hub, card-grid, tool-grid, result-stats, admin-stats, how-steps (4-col variant) | `:335, :936, :1067, :1228, :1517, :1023` |
| 12 | Huge empty hero (118px bottom padding + overlapping card) + 2 empty `.ad-slot` divs | `:799, :841`; `Index.cshtml:176,233` |
| 13 | Unnecessary animations: hero `rise` stagger (`.rise--1/2/3`, `:358–368`), button/card hover lifts (`:172`, `:336–353`), arrow slides, spinner, caret rotations, drawer slide | `:358–368, :172, :336–353` |
| 14 | Generic SaaS landing patterns: eyebrow + huge H1 + lead + 2 CTAs + trust row + stats strip + provider grid + "how it works" + tools + FAQ accordion + latest-content cards | `Views/Home/Index.cshtml`, `_HomeSections.cshtml` |
| 15 | No emoji icons (checked — none in views/CSS; only the "●" text bullet in the Live pill) | — |
| 16 | Inconsistent border radii and button styles | §1.4, §1.5 |
| 17 | 12 different per-company accent colours (incl. purple `#6d28d9`) with `color-mix()` tints | `Services/DiscoCatalog.cs:49–160`; `site.css:956,978,980` |

## 14. Dead code / dead views (design-relevant)

- `Views/Shared/_ServiceSections.cshtml` (60 lines: find-number steps, resources, FAQs, offices) is **referenced nowhere** — grep finds no caller. Its `.steps-grid` 3-column intent is therefore dead (§11).
- `Views/SeoPages/_LegalChrome.cshtml` is **referenced nowhere**; the legal pages use `_LegalHeader` + `_LegalNav` + `_LegalSections` instead.
- `Views/Home/Privacy.cshtml` is **orphaned** (no `HomeController.Privacy` action, no route; `/privacy` redirects to the SeoPages privacy page) and still contains the template placeholder "Use this page to detail your site's privacy policy."
- `Views/Shared/_Layout.cshtml.css` is the untouched ASP.NET template stylesheet, never loaded.
- Dead CSS rules (no matching markup/JS): `.notice-inline` (`:283`), `.stats` legacy grid (`:1236`, kept "for compatibility"), `.company-top` (only in the ≤800px media query, `:1639`), `.seo-company-grid` / `.seo-company-link` (`:1383–1386`), `.region-hub__hero` (`:1396`), `.search-by` labels (`:885` — markup uses `.ru-row`), `.lookup` (shares a rule with `.page-card`, `:315`).

## 15. Prioritized fix list for v2

### P0 — broken / misaligned / wrong content
1. **Step-number badges** (§0): digits invisible + off-centre on every width. Fix the specificity collision (`.how-steps span` / `.steps span` vs `.step-num`), single badge colour, one step treatment site-wide.
2. **Bill-number placeholder truncates** (§2): 548px text in a 508px field at 1440px; worse at 375px. Shorten the placeholder or widen the number column — this is the site's core tool.
3. **Contact page ships placeholder data live** (§8): `privacy@example.com` twice + the "Replace example.com addresses…" TODO visible to visitors. Needs real contact details before v2 ships (content, not CSS).
4. **Tool pages are stubs** (§10): "Bill Estimator" estimates nothing; Peak Hours / Tariff are one paragraph + links. Either build the tools or stop presenting them as tools (rename, or drop from nav/footer/home).
5. **DISCO landing pages are near-empty** (§3): no checker form, duplicated coverage line, bare link list. Highest-SEO-value template, least content.

### P1 — inconsistent
6. **Container widths**: unify on one content width; header/footer inner must match it (§1.1).
7. **Orphan cards**: 13-card DISCO grid, 5-card region grid, 4-card guides grid all leave a lone card on the last row (§2, §4, §6). Change counts per row or make the last row span.
8. **Tool-grid feature card void** (§2): `grid-row: span 2` with only 3 items leaves row 2 empty on desktop.
9. **FAQ lists capped at 820px** (§5): ~340px dead space on the right at desktop on both `/faqs` and home.
10. **No nav active state** on DISCO/region/guide/tool pages (§1.7).
11. **Charges sticky-intro void** (§2) and **legal-page dead gutter** (§8): two-column layouts where one column is mostly empty.
12. **Legal-nav placement differs** between Contact (bottom list) and the other legal pages (right rail) (§8).
13. **Button heights/widths**: 42/44/48/52/56px heights; full-width in some containers, auto in others (§1.4). One primary-button spec.
14. **Brand split**: "iWAPDA Bills" (UI) vs "WAPDA Bills" (titles/legal) and three different taglines (§1.7).
15. **Typography scale**: four H1 sizes, three lead sizes, 22px legal H2s; `max-width: 20ch` wraps that split phrases (§1.3).
16. **Radii/badge sprawl**: 10/12/13/14/15/18/22/24/999px radii; six badge sizes (§1.5, §1.6).
17. **"Guides"/"Careers" story-heads stack** with "View all" under the H2 at ≤800px (§2).
18. **Find-number steps vs home steps**: two different numbered-step treatments for the same content (§11 vs §0).

### P2 — polish
19. **Remove the AI-template tells** (§13): gradients/glows/dot-grid/glass/hover-lift/gradient-text — replace with one flat editorial system; drop the per-company rainbow (12 accent colours) or reduce to one accent.
20. **Hero**: reduce 118px bottom padding / −72px overlap; remove the 2 empty `.ad-slot` divs or fill them.
21. **Trust strip / disco-card / result-stat dividers**: one divider treatment site-wide.
22. **Delete dead code** (§14): `_ServiceSections`, `_LegalChrome`, `Home/Privacy.cshtml`, `_Layout.cshtml.css`, dead CSS rules.
23. **Guide article**: add related guides / proper back-button treatment; stop duplicating excerpt as first paragraph (§6).
24. **Missing/empty states**: give the 640px card a little more presence (it floats on a large empty page); unify back-link styles across Result/Missing/Ke/Error.
25. **"● Live" pill**: replace the text bullet with a proper status dot; stop it wrapping under the bill-tool head on mobile.
26. **"All questions" / "Tariff overview" ghost buttons**: align their placement — one sits under a narrow FAQ column, the other in a sticky intro.
