using Microsoft.EntityFrameworkCore;
using WapdaBill.Data;
using WapdaBill.Models;

namespace WapdaBill.Services;

public static class ContentSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (!db.SiteSettings.Any())
        {
            db.SiteSettings.Add(new SiteSetting
            {
                Id = 1,
                SiteTitle = "Pakistan Electricity Bills | LESCO, MEPCO, FESCO and every DISCO",
                MetaDescription = "Check your duplicate electricity bill online in Pakistan for LESCO, MEPCO, IESCO, K-Electric and all DISCOs. Free, fast, by reference number.",
                MetaKeywords = "Pakistan electricity bill, LESCO bill online, MEPCO duplicate bill, FESCO bill check, IESCO bill, GEPCO bill, PESCO bill, HESCO bill, SEPCO bill, QESCO bill, TESCO bill, HAZECO bill, WAPDA reference number, K-Electric"
            });
        }

        if (!db.BlogPosts.Any())
        {
            var now = DateTime.UtcNow;
            db.BlogPosts.AddRange(
                Guide(now, "How to find an electricity reference number", "how-to-find-an-electricity-reference-number",
                    "The 14-digit reference number is the key to a duplicate WAPDA bill.",
                    "reference number, duplicate bill, 14 digit, electricity bill Pakistan",
                    """
                    Every distribution company on this site looks up the latest bill with the same kind of reference number. It is printed at the top left of a paper bill and it stays with the meter, not with the person who pays it.

                    ## Where to look

                    Count 14 digits. A letter, U or R, is printed beside them. Type the digits here and choose the matching letter. If the letter is hard to read, leave U selected. The lookup tries R on its own when U does not match.

                    ## Customer ID

                    Newer bills also show a shorter customer ID above the reference number. This checker needs the 14-digit reference number; a customer ID works on the official PITC portal.

                    ## What this does not change

                    A duplicate bill is a copy of the bill your company already issued. It does not change units, due date, or the amount payable.
                    """),
                Guide(now.AddMinutes(-1), "What U and R mean on a bill", "what-u-and-r-mean-on-a-bill",
                    "The small letter after the reference number decides which record the portal opens.",
                    "U R code, bill reference, rural urban electricity bill",
                    """
                    Pakistani electricity bills end the reference line with U or R. The online form asks for that letter separately from the 14 digits.

                    ## How to use it

                    Match the letter printed on the bill. U is the usual choice. R is the other record marker. Entering the wrong letter is the most common reason a valid number appears to have no bill.

                    ## If the print is unclear

                    Try U first. This site then asks the same company for R before it tells you the bill was not found. You do not need to run the search twice.
                    """),
                Guide(now.AddMinutes(-2), "Which DISCO covers your city", "which-disco-covers-your-city",
                    "Pick the distribution company for your city before you search a reference number.",
                    "LESCO MEPCO FESCO IESCO GEPCO PESCO HESCO SEPCO QESCO TESCO HAZECO",
                    """
                    A reference number belongs to one distribution company. Searching it under the wrong company returns no bill.

                    ## Punjab

                    - LESCO covers Lahore, Kasur, Sheikhupura, Nankana Sahib and Okara.
                    - GEPCO covers Gujranwala, Sialkot, Gujrat, Narowal, Hafizabad and Mandi Bahauddin.
                    - FESCO covers Faisalabad, Sargodha, Jhang and the nearby districts.
                    - MEPCO covers Multan, Bahawalpur, Dera Ghazi Khan, Rahim Yar Khan and south Punjab.
                    - IESCO covers Islamabad, Rawalpindi, Attock, Jhelum and Chakwal.

                    ## Other provinces

                    - HAZECO, PESCO and TESCO cover Khyber Pakhtunkhwa, including Hazara and the merged districts.
                    - HESCO and SEPCO cover Sindh outside Karachi. K-Electric uses its own 13-digit account number.
                    - QESCO covers Quetta and most of Balochistan.
                    """),
                Guide(now.AddMinutes(-3), "How to spot a fake WAPDA job fee", "how-to-spot-a-fake-wapda-job-fee",
                    "A real distribution-company vacancy does not start with a private fee demand.",
                    "WAPDA jobs, fake recruitment, DISCO careers",
                    """
                    Recruitment for a distribution company is announced by that company. A message that asks for a fee, a jazzcash transfer, or a WhatsApp form before any official notice is not a job offer.

                    ## Check these points

                    - The notice names the company, the posts, and a closing date.
                    - The application address is on that company's own website.
                    - No one asks you to pay this website, or a middleman, to "confirm" a WAPDA seat.

                    ## Where to follow official notices

                    Follow the company's own notice channels for recruitment. This site does not take applications or payments.
                    """));
        }

        await db.SaveChangesAsync();

        // The 7 guides approved 2026-12-08 (keyword map §8). Unlike the block
        // above, which only seeds when the table is empty, this inserts any of
        // the 7 whose slug is missing — so the live DB gains exactly 7 rows on
        // the deploy restart (4 -> 11 BlogPosts). Existing rows are untouched.
        var existingSlugs = db.BlogPosts
            .AsNoTracking()
            .Select(post => post.Slug)
            .ToHashSet(StringComparer.Ordinal);
        var newGuides = GuideSeedData.NewGuides(DateTime.UtcNow)
            .Where(post => !existingSlugs.Contains(post.Slug))
            .ToList();
        if (newGuides.Count > 0)
        {
            db.BlogPosts.AddRange(newGuides);
            await db.SaveChangesAsync();
        }

        await SeedContentSettingsAsync(db);
        await AuditFix20261221Async(db);
        await ClaudeFix20261222Async(db);
        await RemoveHomeCmsImage20261222Async(db);
        await MergeHomeDesc20261226Async(db);
        await AjkedChecker20261227Async(db);
        await PeakTariffDescBind20261224Async(db);
        await ToolHeroReal20261224Async(db);
        await UnpublishDummyGuideAsync(db);
    }

    /// <summary>
    /// Issue 11 (Saad 2026-12-12): the "Test Page - Dummy Content" guide was
    /// created to check publishing and is still Published on the live site.
    /// Unpublish it — narrow match, row kept, idempotent: once unpublished
    /// this is a no-op, and re-publishing it deliberately in Admin would
    /// only last until the next restart, which is the point.
    /// </summary>
    public static async Task UnpublishDummyGuideAsync(AppDbContext db)
    {
        var dummies = await db.BlogPosts
            .Where(post => post.IsPublished
                && (post.Slug == "test-page-dummy-content"
                    || (post.Title.StartsWith("Test Page") && post.Title.Contains("Dummy"))))
            .ToListAsync();
        foreach (var dummy in dummies)
        {
            dummy.IsPublished = false;
            dummy.UpdatedAt = DateTime.UtcNow;
            Console.WriteLine($"[admin-fix] Unpublished dummy test guide '{dummy.Title}' (/guides/{dummy.Slug}).");
        }

        if (dummies.Count > 0)
        {
            await db.SaveChangesAsync();
        }
    }

    /// <summary>
    /// Seeds every editable string from <see cref="ContentDefaults"/> verbatim.
    /// Only missing (Group, Key) rows are inserted, so existing edits are never
    /// overwritten and re-running is safe.
    /// </summary>
    public static async Task SeedContentSettingsAsync(AppDbContext db)
    {
        var existing = db.ContentSettings
            .AsNoTracking()
            .Select(setting => setting.Group + "\n" + setting.Key)
            .ToHashSet(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        var missing = ContentDefaults.Groups
            .SelectMany(group => group.Fields.Select(field => (group.Id, field)))
            .Where(pair => !existing.Contains(pair.Id + "\n" + pair.field.Key))
            .Select(pair => new ContentSetting
            {
                Group = pair.Id,
                Key = pair.field.Key,
                Value = pair.field.Default,
                UpdatedAt = now,
            })
            .ToList();
        if (missing.Count > 0)
        {
            db.ContentSettings.AddRange(missing);
            await db.SaveChangesAsync();
        }

        // One-time corrections for seeded defaults that were wrong when
        // first shipped (2026-12-09): the footer link7 title pointed at
        // the wrong link ("All Calculators & Tools" on the /assistant
        // link — the visible footer duplicate), and the card CTA was
        // the generic "Check bill". Only rows still holding the exact
        // old default are fixed, so a deliberate admin edit is never
        // overwritten; after the first fix this is a no-op.
        var fixes = new (string Group, string Key, string OldValue, string NewValue)[]
        {
            ("providers", "footer.col2.link7.title", "All Calculators & Tools", "AI Bill Assistant"),
            ("home", "disco.card.check", "Check bill", "Check {name} Bill"),
            // Careers removed (2026-12-11): FAQ 7 and resource 7 were the
            // careers entries; the guides headings mentioned careers too.
            ("faqs", "faq.7.q", "Are the career pages job ads?", "How do I spot a fake WAPDA job fee?"),
            ("faqs", "faq.7.a", "No. They explain where a company publishes its own notices. This site does not collect applications or payments.", "A real distribution-company vacancy never asks for a fee before an official notice. Our guide 'How to spot a fake WAPDA job fee' lists the checks."),
            ("faqs", "resources.7.title", "Career notices", "AI Bill Assistant"),
            ("faqs", "resources.7.detail", "Where companies publish recruitment. This site does not take fees or CVs.", "Ask Meter Dost about your bill, DISCO, or charges."),
            ("guides", "guides.index.heading", "Notes on bills, companies, and careers", "Notes on bills and companies"),
            ("guides", "guides.index.lead", "Practical reading for a Pakistan electricity bill: the reference number, the company that owns it, and how recruitment notices should look.", "Practical reading for a Pakistan electricity bill: the reference number and the company that owns it."),
            // Contact email (Saad 2026-12-12): the real mailbox is not ready
            // yet, so the placeholder privacy@example.com becomes
            // wapdabills@gmail.com for now. Saad will send the real address
            // later; swapping it is one field in Admin → Site content →
            // Contact. Only rows still holding the exact placeholder move.
            ("contact", "contact.email.public", "privacy@example.com", "info@apnabills.pk"),
            ("contact", "contact.email.privacy", "privacy@example.com", "info@apnabills.pk"),
            ("contact", "contact.email.public", "wapdabills@gmail.com", "info@apnabills.pk"),
            ("contact", "contact.email.privacy", "wapdabills@gmail.com", "info@apnabills.pk"),
            ("home", "why.heading.highlight", "iWAPDA", "Apna"),
        };
        foreach (var fix in fixes)
        {
            var row = await db.ContentSettings
                .FirstOrDefaultAsync(s => s.Group == fix.Group && s.Key == fix.Key);
            if (row is not null && row.Value == fix.OldValue)
            {
                row.Value = fix.NewValue;
                row.UpdatedAt = now;
            }
        }

        // Rebrand 2026-12-21: domain apnabills.pk bought, site name is now
        // Apna Bills everywhere. Existing CMS rows still hold the old brand
        // in values (brand, legal, contact, page meta/FAQs), so replace the
        // exact brand phrases in stored content. Generic WAPDA references
        // (official body, job-fee guide, reference-number keywords) are NOT
        // the brand and stay. Idempotent: after the first run no old phrase
        // remains, so this is a no-op on later restarts.
        static string Rebrand(string value) => value
            .Replace("iWAPDA Bills", "Apna Bills", StringComparison.Ordinal)
            .Replace("WAPDA Bills", "Apna Bills", StringComparison.Ordinal)
            .Replace("wapdabills@gmail.com", "info@apnabills.pk", StringComparison.Ordinal)
            .Replace("wapda-bills.duckdns.org", "apnabills.pk", StringComparison.Ordinal);
        foreach (var row in await db.ContentSettings.ToListAsync())
        {
            var updated = Rebrand(row.Value);
            if (updated != row.Value)
            {
                row.Value = updated;
                row.UpdatedAt = now;
            }
        }
        // Exact chosen Apna Bills logo (Saad 2026-12-21), one-time: set
        // brand.logo to the built-in wordmark unless already set by this
        // migration, so a later deliberate admin logo change is kept.
        var logoMarker = await db.ContentSettings.FirstOrDefaultAsync(s => s.Group == "brand" && s.Key == "logo.apnabills2026");
        if (logoMarker is null)
        {
            var logoRow = await db.ContentSettings.FirstOrDefaultAsync(s => s.Group == "brand" && s.Key == "logo");
            if (logoRow is null)
                db.ContentSettings.Add(new ContentSetting { Group = "brand", Key = "logo", Value = "/img/apna-bills-logo.png", UpdatedAt = now });
            else { logoRow.Value = "/img/apna-bills-logo.png"; logoRow.UpdatedAt = now; }
            db.ContentSettings.Add(new ContentSetting { Group = "brand", Key = "logo.apnabills2026", Value = "1", UpdatedAt = now });
        }

        foreach (var post in await db.BlogPosts.ToListAsync())
        {
            var title = Rebrand(post.Title);
            var excerpt = Rebrand(post.Excerpt);
            var body = Rebrand(post.Body);
            var meta = Rebrand(post.MetaDescription);
            var heading = post.Heading is null ? null : Rebrand(post.Heading);
            if (title != post.Title || excerpt != post.Excerpt || body != post.Body || meta != post.MetaDescription || heading != post.Heading)
            {
                post.Title = title;
                post.Excerpt = excerpt;
                post.Body = body;
                post.MetaDescription = meta;
                post.Heading = heading;
                post.UpdatedAt = now;
            }
        }

        // Per-page FAQs (2026-12-11): the homepage's 5 FAQs move into the
        // per-page system ("pagefaqs", key "/"), so they are edited in
        // Admin → Pages → Homepage → FAQs section. One-time insert only —
        // after this, the admin's edits are the source of truth and the
        // old "sections" homefaq rows are only a fallback. Every other
        // page defaults to no FAQs (no row = empty), so nothing new is
        // published.
        if (!await db.ContentSettings.AnyAsync(s => s.Group == ContentSettingsService.PageFaqsGroup && s.Key == "/"))
        {
            db.ContentSettings.Add(new ContentSetting
            {
                Group = ContentSettingsService.PageFaqsGroup,
                Key = "/",
                Value = ContentSettingsService.PageFaqsToJson(SiteContent.HomeFaqs),
                UpdatedAt = now,
            });
        }

        await db.SaveChangesAsync();
    }


    /// <summary>
    /// Audit fix round 2026-12-21 (Saad: fix the 30 audit issues one by
    /// one). One-time, marker-guarded cleanup of stored CMS content that
    /// code defaults cannot reach: 2027 year-stuffing in title/H1/FAQ
    /// fields (AB-06), contradictory Customer ID / AJKED copy (AB-04),
    /// geography slips (AB-29), awkward exact-match phrasing (AB-15) and
    /// trust wording (AB-07/08). Dated facts in guide bodies (e.g. a
    /// tariff period ending Feb 2027) are not touched. After the marker
    /// row exists this never runs again, so later admin edits stand.
    /// </summary>
    public static async Task AuditFix20261221Async(AppDbContext db)
    {
        const string markerKey = "audit.20261221.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var phrases = new (string Old, string New)[]
        {
            ("Switch the search to Customer ID if that is the number you have.",
             "This checker needs the 14-digit reference number; a customer ID works on the official PITC portal."),
            ("Switch the search to Customer ID when that is the only number you have.",
             "This checker needs the 14-digit reference number; a customer ID works on the official PITC portal."),
            ("switch the search to Customer ID",
             "use the customer ID on the official PITC portal"),
            ("If you only have the shorter customer ID, enter those digits instead.",
             "If you only have the shorter customer ID, use it on the official PITC portal; this checker needs the 14-digit reference number."),
            ("Type your reference number or consumer ID into the input field and click Check Bill.",
             "Type your 14-digit reference number and click Check Bill."),
            ("then check your duplicate bill with the 14-digit reference number or consumer ID.",
             "then check your duplicate bill with the 14-digit reference number."),
            ("Enter the 14-digit reference number or consumer ID after selecting QESCO in the bill checker.",
             "Enter the 14-digit reference number after selecting QESCO in the bill checker."),
            ("Enter the 14-digit reference number or consumer ID from your bill.",
             "Enter the 14-digit reference number from your bill."),
            ("directly below the reference number", "near the reference number"),
            ("When you check a bill, you may enter a 14-digit reference number or a consumer/customer ID.",
             "When you check a bill here, you enter a 14-digit reference number (or a 13-digit K-Electric account number for guidance)."),
            ("AJKED bills are issued outside the standard WAPDA/PITC duplicate-bill flow used by mainland DISCOs. Use official AJK electricity channels for account and payment questions, then return here for other Pakistan DISCOs.",
             "AJKED bills are on the official PITC portal with an 18-digit reference number. This site links you to that page because its checker uses the 14-digit mainland format."),
            ("Azad Jammu & Kashmir electricity accounts are generally handled under AJKED and related local arrangements, which sit outside the standard WAPDA/PITC duplicate-bill flow used by mainland DISCOs.",
             "Azad Jammu and Kashmir electricity accounts are handled by AJKED. AJK bills are on the official PITC portal with an 18-digit reference number, not the 14-digit mainland format."),
            ("Gujranwala, Sialkot, Gujarat", "Gujranwala, Sialkot, Gujrat"),
            ("Peshawar, Swat, Abbottabad", "Peshawar, Mardan, Swat"),
            ("Regions — Punjab, Sindh, KPK, Balochistan & Islamabad",
             "Provinces and areas covered, including Islamabad and AJK"),
            ("Fast, free, live duplicate bills for LESCO, MEPCO, IESCO, K-Electric, FESCO, PESCO, GEPCO, HESCO, SEPCO, and QESCO — plus HAZECO and TESCO.",
             "Fast, free duplicate bills for LESCO, MEPCO, IESCO, FESCO, PESCO, GEPCO, HESCO, SEPCO, QESCO, HAZECO and TESCO, with guidance for K-Electric and AJKED."),
            ("For electricity bill check online Punjab users and electricity bill check online KPK users, the steps are the same.",
             "The steps are the same in every province."),
            ("electricity bill check online Punjab users", "users in Punjab"),
            ("electricity bill check online KPK users", "users in Khyber Pakhtunkhwa"),
            ("Punjab Electricity Bills Online Check & Distribution Companies", "Electricity bills in Punjab"),
            ("Sindh Electricity Bills Online Check & Distribution Companies", "Electricity bills in Sindh"),
            ("KPK Electricity Bills Online Check & Distribution Companies", "Electricity bills in Khyber Pakhtunkhwa"),
            ("Balochistan Electricity Bills Online Check & Distribution Companies", "Electricity bills in Balochistan"),
            ("Kashmir & GB Electricity Bills Online Check & Guidance", "Electricity bills in Kashmir and GB"),
            ("Apna Bills is a consumer-facing electricity bill checker portal for Pakistan.",
             "Apna Bills is an independent consumer electricity bill checker portal for Pakistan. It is not a government or DISCO service."),
            ("For website feedback, privacy questions, or legal notices about this portal, use the Contact Us page.",
             "For website feedback, privacy questions, or legal notices about this portal, email info@apnabills.pk or use the Contact Us page."),
            ("For privacy or legal questions about this website, use the Contact Us page or email the privacy address published there.",
             "For privacy or legal questions about this website, email info@apnabills.pk or use the Contact Us page."),
            ("contact us using the privacy email on the Contact page", "contact us at info@apnabills.pk"),
            ("/img/apna-bills-logo.png", "/img/apna-bills-logo.webp"),
        };

        static string ApplyPhrases(string value, (string Old, string New)[] phrases)
        {
            foreach (var (oldValue, newValue) in phrases)
            {
                value = value.Replace(oldValue, newValue, StringComparison.Ordinal);
            }

            return value;
        }

        // Strip a stuffed forward year from title-like fields only:
        // "LESCO Bill Online Check 2027" -> "LESCO Bill Online Check".
        static string StripStuffedYear(string value) =>
            System.Text.RegularExpressions.Regex.Replace(
                value, @"\s+2027(?=\s*(\||-|$))", "", System.Text.RegularExpressions.RegexOptions.None)
            .Replace(" 2027?", "?", StringComparison.Ordinal)
            .Replace(" 2027 |", " |", StringComparison.Ordinal);

        static bool IsTitleLike(string group, string key) =>
            group == ContentSettingsService.PageFaqsGroup
            || key.Contains("metatitle", StringComparison.OrdinalIgnoreCase)
            || key.Contains("heading", StringComparison.OrdinalIgnoreCase)
            || key.EndsWith(".title", StringComparison.OrdinalIgnoreCase)
            || key.EndsWith(".h1", StringComparison.OrdinalIgnoreCase)
            || key == "seo.title";

        foreach (var row in await db.ContentSettings.ToListAsync())
        {
            var updated = ApplyPhrases(row.Value, phrases);
            if (IsTitleLike(row.Group, row.Key))
            {
                updated = StripStuffedYear(updated);
            }

            // Exact-value corrections (only rows still holding the old
            // shipped default; deliberate admin edits stand).
            updated = (row.Group, row.Key, updated) switch
            {
                ("home", "trust.2.value", "5") => "4",
                ("home", "why.2.title", "100% Secure") => "Private by design",
                ("home", "why.2.text", "Your data is safe and protected with us.")
                    => "No account and no payment details are asked for here.",
                ("home", "disco.ajked.coverage", "Azad Kashmir")
                    => "Azad Jammu and Kashmir, 18-digit reference",
                ("providers", "disco.tesco.coverage", "Merged tribal districts")
                    => "Merged tribal districts, headquarters Peshawar",
                ("providers", "nav.disco.tesco.description", "Merged tribal districts")
                    => "Merged tribal districts, headquarters Peshawar",
                _ => updated,
            };

            if (updated != row.Value)
            {
                row.Value = updated;
                row.UpdatedAt = now;
            }
        }

        foreach (var post in await db.BlogPosts.ToListAsync())
        {
            var title = StripStuffedYear(ApplyPhrases(post.Title, phrases));
            var heading = post.Heading is null ? null : StripStuffedYear(ApplyPhrases(post.Heading, phrases));
            var body = ApplyPhrases(post.Body, phrases);
            var excerpt = ApplyPhrases(post.Excerpt, phrases);
            if (title != post.Title || heading != post.Heading || body != post.Body || excerpt != post.Excerpt)
            {
                post.Title = title;
                post.Heading = heading;
                post.Body = body;
                post.Excerpt = excerpt;
                post.UpdatedAt = now;
            }
        }

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }


    /// <summary>
    /// Claude-audit fix round 2026-12-22 (Saad: fix sab issues). The
    /// 2026-12-21 sweep stripped " 2027" only before |/-/$/?, leaving
    /// "in 2027" stuffed through DISCO body copy, guide excerpts, alt
    /// text and meta descriptions, plus dangling "in" headings it
    /// created ("How to Read Your Electricity Bill in"). This one-time,
    /// marker-guarded sweep cleans stored CMS content properly:
    /// stuffed year phrases, dangling "in", legacy /blog and
    /// /calculators links, the mismatched generator-fuel tool alt,
    /// awkward templated DISCO phrasing, and the LESCO complaint-cell
    /// wording (0320-0520888 is LESCO's published power-failure
    /// complaint cell; 118 stays the primary complaint line).
    /// Dated facts survive: month-year ranges ("December 2026 to
    /// February 2027 bills") and "purchase price for 2027, ..." are
    /// not touched. After the marker exists this never runs again.
    /// </summary>
    public static async Task ClaudeFix20261222Async(AppDbContext db)
    {
        const string markerKey = "claude.20261222.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;
        const string discoNames = "LESCO|MEPCO|IESCO|FESCO|GEPCO|PESCO|HAZECO|TESCO|HESCO|SEPCO|QESCO|AJKED|K-Electric";

        static string Clean(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            // Legacy internal links -> canonical hubs.
            value = value
                .Replace("href=\"/blog\"", "href=\"/guides\"", StringComparison.OrdinalIgnoreCase)
                .Replace("href=\"/blog/", "href=\"/guides/", StringComparison.OrdinalIgnoreCase)
                .Replace("href='/blog'", "href='/guides'", StringComparison.OrdinalIgnoreCase)
                .Replace("href='/blog/", "href='/guides/", StringComparison.OrdinalIgnoreCase)
                .Replace("](/blog)", "](/guides)", StringComparison.OrdinalIgnoreCase)
                .Replace("](/blog/", "](/guides/", StringComparison.OrdinalIgnoreCase)
                .Replace("href=\"/calculators\"", "href=\"/tools\"", StringComparison.OrdinalIgnoreCase)
                .Replace("href='/calculators'", "href='/tools'", StringComparison.OrdinalIgnoreCase)
                .Replace("](/calculators)", "](/tools)", StringComparison.OrdinalIgnoreCase);

            // LESCO complaint wording: 118 first, complaint cell labelled
            // for power failures (its published purpose).
            value = value
                .Replace("The LESCO complaint cell number is 0320-0520888. Use it for LESCO billing and supply complaints.",
                    "For power failures, LESCO also lists its complaint cell on 0320-0520888. For billing complaints, call 118 first.",
                    StringComparison.Ordinal)
                .Replace("Call 118 for power complaints. The LESCO complaint cell number is 0320-0520888.",
                    "Call 118 for complaints, or SMS 8118. For power failures, LESCO also lists its complaint cell on 0320-0520888.",
                    StringComparison.Ordinal);

            // Customer ID contradiction in meta copy.
            value = value
                .Replace("Enter your 14 digit reference number or customer ID and view your duplicate bill free.",
                    "Enter your 14 digit reference number and view your duplicate bill free.",
                    StringComparison.OrdinalIgnoreCase)
                .Replace("reference number or customer ID", "reference number", StringComparison.OrdinalIgnoreCase);

            // Awkward templated DISCO phrasing.
            value = System.Text.RegularExpressions.Regex.Replace(value,
                $@"This is the simple way for a bill check online ({discoNames}) users can do from home\.",
                "This is the simple way for $1 users to check a bill from home.");
            value = System.Text.RegularExpressions.Regex.Replace(value,
                $@"For an online bill check ({discoNames}) (\w+) users follow the same steps",
                "$1 users in $2 follow the same steps");
            value = System.Text.RegularExpressions.Regex.Replace(value,
                $@"A ({discoNames}) bill online check \w+ users do here also works for",
                "The same $1 bill check also works for");
            value = System.Text.RegularExpressions.Regex.Replace(value,
                $@"This ({discoNames}) bill check online duplicate copy shows",
                "This $1 duplicate bill copy shows");
            value = System.Text.RegularExpressions.Regex.Replace(value,
                $@"bill check online ({discoNames}) users",
                "$1 users checking a bill online");
            value = value.Replace("This electricity bill online check is free",
                "This online electricity bill check is free", StringComparison.OrdinalIgnoreCase);

            // Stuffed forward year: "in 2027" phrases anywhere.
            value = System.Text.RegularExpressions.Regex.Replace(value,
                @"\s+in 2027\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            // "check 2027 on ApnaBills" / "your 2027 bill" (not month-year).
            value = System.Text.RegularExpressions.Regex.Replace(value,
                @"(?<!\b(?:January|February|March|April|May|June|July|August|September|October|November|December))\s+2027(?=\s+\w)",
                " ");
            // Trailing stuffed year before punctuation / tag / end.
            value = System.Text.RegularExpressions.Regex.Replace(value,
                @"\s+2027(?=\s*(?:\||-|–|\?|\.|</h[1-6]>|</a>|""|$))", "",
                System.Text.RegularExpressions.RegexOptions.Multiline);

            // Dangling "in" left by year stripping.
            value = value
                .Replace(" in guide illustration", " guide illustration", StringComparison.OrdinalIgnoreCase)
                .Replace(" in illustration", " illustration", StringComparison.OrdinalIgnoreCase);
            value = System.Text.RegularExpressions.Regex.Replace(value,
                @"\s+in(?=\s*(?:\||\?|</h[1-6]>|</a>|""|$))", "",
                System.Text.RegularExpressions.RegexOptions.Multiline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            return value;
        }

        var checkerAltWasGenerator = false;
        foreach (var row in await db.ContentSettings.ToListAsync())
        {
            var updated = Clean(row.Value);
            // Mismatched tool art/alt on the bill-checker card.
            if (row.Group == "providers" && row.Key == "nav.tool.bill-checker.image.alt"
                && updated.Contains("generator", StringComparison.OrdinalIgnoreCase))
            {
                checkerAltWasGenerator = true;
                updated = "Electricity Bill Checker illustration";
            }

            if (updated != row.Value)
            {
                row.Value = updated;
                row.UpdatedAt = now;
            }
        }

        // If the checker card image itself is the generator upload,
        // point it back at the shipped checker art.
        var checkerImage = await db.ContentSettings.FirstOrDefaultAsync(
            s => s.Group == "providers" && s.Key == "nav.tool.bill-checker.image");
        if (checkerAltWasGenerator && checkerImage is not null
            && checkerImage.Value.Contains("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            checkerImage.Value = "/img/tools/bill-checker.webp";
            checkerImage.UpdatedAt = now;
        }

        foreach (var post in await db.BlogPosts.ToListAsync())
        {
            var title = Clean(post.Title);
            var heading = post.Heading is null ? null : Clean(post.Heading);
            var excerpt = Clean(post.Excerpt);
            var body = Clean(post.Body);
            var meta = Clean(post.MetaDescription);
            if (title != post.Title || heading != post.Heading || excerpt != post.Excerpt
                || body != post.Body || meta != post.MetaDescription)
            {
                post.Title = title;
                post.Heading = heading;
                post.Excerpt = excerpt;
                post.Body = body;
                post.MetaDescription = meta;
                post.UpdatedAt = now;
            }
        }

        foreach (var page in await db.CmsCustomPages.ToListAsync())
        {
            var name = Clean(page.PageName);
            var heading = Clean(page.PageHeading);
            var alt = page.PageImageAlt is null ? null : Clean(page.PageImageAlt);
            var metaTitle = Clean(page.MetaTitle);
            var metaDesc = Clean(page.MetaDescription);
            var d1 = Clean(page.Description1);
            var d2 = Clean(page.Description2);
            var d3 = Clean(page.Description3);
            if (name != page.PageName || heading != page.PageHeading || alt != page.PageImageAlt
                || metaTitle != page.MetaTitle || metaDesc != page.MetaDescription
                || d1 != page.Description1 || d2 != page.Description2 || d3 != page.Description3)
            {
                page.PageName = name;
                page.PageHeading = heading;
                page.PageImageAlt = alt;
                page.MetaTitle = metaTitle;
                page.MetaDescription = metaDesc;
                page.Description1 = d1;
                page.Description2 = d2;
                page.Description3 = d3;
                page.UpdatedAt = now;
            }
        }

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Saad 2026-12-22: remove the mobile-phone image section that was
    /// rendering below the home Guides. It came from the home CMS extra
    /// fields, so clear the stored home hero and strip images embedded
    /// in its description/info blocks once. Text in those blocks is
    /// preserved; the render guard in _CmsExtraSections also keeps a
    /// home CMS image from reappearing there.
    /// </summary>
    public static async Task RemoveHomeCmsImage20261222Async(AppDbContext db)
    {
        const string markerKey = "home.mobile-image-remove.20261222.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var homeKeys = new[]
        {
            "/.hero", "/.hero.alt", "/.desc1", "/.desc2", "/.desc3", "/.info1", "/.info2",
        };
        var rows = await db.ContentSettings
            .Where(s => s.Group == ContentSettingsService.CmsPageGroup && homeKeys.Contains(s.Key))
            .ToListAsync();

        foreach (var row in rows)
        {
            var updated = row.Key is "/.hero" or "/.hero.alt"
                ? ""
                : System.Text.RegularExpressions.Regex.Replace(
                    System.Text.RegularExpressions.Regex.Replace(
                        row.Value,
                        @"<figure\b[^>]*>\s*(?:<img\b[^>]*>\s*)+(?:<figcaption\b[^>]*>.*?</figcaption>\s*)?</figure>",
                        "",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase
                        | System.Text.RegularExpressions.RegexOptions.Singleline),
                    @"<img\b[^>]*>",
                    "",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (row.Key is not ("/.hero" or "/.hero.alt"))
            {
                var textOnly = System.Text.RegularExpressions.Regex.Replace(updated, @"<[^>]+>|&nbsp;", "");
                if (string.IsNullOrWhiteSpace(textOnly))
                {
                    updated = "";
                }
            }

            if (updated != row.Value)
            {
                row.Value = updated;
                row.UpdatedAt = now;
            }
        }

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Saad 2026-12-26: home page uses Description 1 only for now. Move all
    /// existing Description 2 and Description 3 content into Description 1
    /// (appended in order, formatting preserved), then empty 2 and 3.
    /// Exact before-values are backed up as JSON in a brand setting.
    /// One-time, marker-guarded: future manual additions to Description
    /// 2/3 in Admin are never touched again and render at their bound
    /// positions.
    /// </summary>
    public static async Task MergeHomeDesc20261226Async(AppDbContext db)
    {
        const string markerKey = "home.desc-merge.20261226.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var keys = new[] { "/.desc1", "/.desc2", "/.desc3" };
        var rows = await db.ContentSettings
            .Where(s => s.Group == ContentSettingsService.CmsPageGroup && keys.Contains(s.Key))
            .ToListAsync();
        string Get(string key) => rows.FirstOrDefault(r => r.Key == key)?.Value ?? "";
        void Set(string key, string value)
        {
            var row = rows.FirstOrDefault(r => r.Key == key);
            if (row is null)
            {
                row = new ContentSetting
                {
                    Group = ContentSettingsService.CmsPageGroup,
                    Key = key,
                    Value = value,
                    UpdatedAt = now,
                };
                db.ContentSettings.Add(row);
                rows.Add(row);
            }
            else
            {
                row.Value = value;
                row.UpdatedAt = now;
            }
        }

        var desc1 = Get("/.desc1");
        var desc2 = Get("/.desc2");
        var desc3 = Get("/.desc3");

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = "home.desc-merge.20261226.backup",
            Value = System.Text.Json.JsonSerializer.Serialize(new { desc1, desc2, desc3 }),
            UpdatedAt = now,
        });

        var parts = new[] { desc1, desc2, desc3 }
            .Where(p => !string.IsNullOrWhiteSpace(
                System.Text.RegularExpressions.Regex.Replace(p, @"<[^>]+>|&nbsp;", "")))
            .Select(p => p.Trim())
            .ToList();
        Set("/.desc1", string.Join("<p>&nbsp;</p>", parts));
        Set("/.desc2", "");
        Set("/.desc3", "");

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Saad 2026-12-24: Peak Hours guide and Per Unit Tariff are not tools,
    /// so their static chart sections are gone from the views. The exact
    /// existing chart text/tables move into the Description 1 editor
    /// (cmspage desc1, one editor, gap between the two peak tables) so the
    /// team updates them dynamically in Admin from now on; the existing
    /// "How to Use ..." block moves to Description 2 wherever it was
    /// stored (Body/Description 3/Info), Description 3 and FAQs stay as
    /// bound. One-time, marker-guarded: after this run admin edits stand
    /// and nothing is re-seeded or moved again.
    /// </summary>
    public static async Task PeakTariffDescBind20261224Async(AppDbContext db)
    {
        const string markerKey = "peak-tariff.descbind.20261224.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;

        async Task<string> GetAsync(string group, string key) =>
            (await db.ContentSettings.FirstOrDefaultAsync(s => s.Group == group && s.Key == key))?.Value ?? "";

        async Task SetAsync(string group, string key, string value)
        {
            var row = await db.ContentSettings.FirstOrDefaultAsync(s => s.Group == group && s.Key == key);
            if (row is null)
            {
                db.ContentSettings.Add(new ContentSetting { Group = group, Key = key, Value = value, UpdatedAt = now });
            }
            else
            {
                row.Value = value;
                row.UpdatedAt = now;
            }
        }

        static string Esc(string value) => System.Net.WebUtility.HtmlEncode(value);

        string PeakDesc1()
        {
            var seasonRows = string.Join("", TariffRates.PeakWindows.Select(w =>
                $"<tr><td>{Esc(w.Season)}</td><td>{Esc(w.ExWapda)}</td><td>{Esc(w.Karachi)}</td></tr>"));
            return
                "<h2>Peak hours by season</h2>" +
                "<p>Ex-WAPDA DISCOs: LESCO, MEPCO, FESCO, IESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO and TESCO. Source: NEPRA schedule of tariff.</p>" +
                "<table class=\"tariff-table\"><thead><tr><th scope=\"col\">Season</th><th scope=\"col\">Peak hours — ex-WAPDA DISCOs</th><th scope=\"col\">Peak hours — K-Electric (Karachi)</th></tr></thead>" +
                $"<tbody>{seasonRows}</tbody></table>" +
                "<p>The window applies seven days a week — there is no Sunday or holiday exemption. Pakistan does not observe daylight saving time, so the clock times stand as printed.</p>" +
                "<p>&nbsp;</p>" +
                "<h2 style=\"margin-top: 2rem;\">Peak vs off-peak rates (time-of-use)</h2>" +
                $"<p>Residential time-of-use rates, Rs per unit, from {Esc(TariffRates.Source)}:</p>" +
                "<table class=\"tariff-table\"><thead><tr><th scope=\"col\">Area</th><th scope=\"col\">Peak (Rs/unit)</th><th scope=\"col\">Off-peak (Rs/unit)</th></tr></thead><tbody>" +
                $"<tr><td>Ex-WAPDA DISCOs</td><td class=\"num\">{TariffRates.TouPeakExWapda:0.00}</td><td class=\"num\">{TariffRates.TouOffPeakExWapda:0.00}</td></tr>" +
                $"<tr><td>K-Electric (Karachi)</td><td class=\"num\">{TariffRates.TouPeakKarachi:0.00}</td><td class=\"num\">{TariffRates.TouOffPeakKarachi:0.00}</td></tr>" +
                "</tbody></table>" +
                $"<p>Time-of-use connections (sanctioned load 5 kW and above) also carry a fixed charge of Rs {TariffRates.TouFixedPerKw:N0} per kW per month.</p>";
        }

        string TariffDesc1()
        {
            var rows = string.Join("", TariffRates.Table.Select(row =>
                $"<tr><td>{Esc(row.Category)}</td><td>{Esc(row.Units)}</td><td class=\"num\">{row.Rate:0.00}</td>" +
                $"<td class=\"num\">{(row.FixedPerKw == 0 ? "None" : "Rs " + row.FixedPerKw.ToString("N0"))}</td></tr>"));
            return
                "<h2>Residential tariff slabs — domestic, under 5 kW</h2>" +
                $"<p>Source: {Esc(TariffRates.Source)}.</p>" +
                "<table class=\"tariff-table\"><thead><tr><th scope=\"col\">Category</th><th scope=\"col\">Units a month</th><th scope=\"col\">Rs per unit</th><th scope=\"col\">Fixed charge (Rs per kW/month)</th></tr></thead>" +
                $"<tbody>{rows}</tbody></table>";
        }

        var pages = new[]
        {
            (Url: "/peak-hours-guide", Group: "tools.peak",
                HowMarker: "How to Use This Peak Hours Guide",
                ChartMarker: "Peak hours by season", Desc1Html: PeakDesc1()),
            (Url: "/unit-rates-tariff", Group: "tools.tariff",
                HowMarker: "How to Use These Unit Rates",
                ChartMarker: "Residential tariff slabs", Desc1Html: TariffDesc1()),
        };

        foreach (var page in pages)
        {
            string CmsKey(string field) => ContentSettingsService.CmsKey(page.Url, field);

            // "How to Use ..." -> Description 2, from wherever it lives now.
            var desc2 = await GetAsync(ContentSettingsService.CmsPageGroup, CmsKey("desc2"));
            if (!desc2.Contains(page.HowMarker, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var (group, key) in new[]
                         {
                             (ContentSettingsService.CmsPageGroup, CmsKey("desc3")),
                             (ContentSettingsService.CmsPageGroup, CmsKey("info1")),
                             (ContentSettingsService.CmsPageGroup, CmsKey("info2")),
                             (page.Group, "body"),
                         })
                {
                    var value = await GetAsync(group, key);
                    if (!value.Contains(page.HowMarker, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    await SetAsync(ContentSettingsService.CmsPageGroup, CmsKey("desc2"),
                        string.IsNullOrWhiteSpace(desc2) ? value : value + "<p>&nbsp;</p>" + desc2);
                    await SetAsync(group, key, "");
                    break;
                }
            }

            // Chart section(s) -> Description 1 editor, existing text kept.
            var desc1 = await GetAsync(ContentSettingsService.CmsPageGroup, CmsKey("desc1"));
            if (!desc1.Contains(page.ChartMarker, StringComparison.OrdinalIgnoreCase))
            {
                await SetAsync(ContentSettingsService.CmsPageGroup, CmsKey("desc1"),
                    string.IsNullOrWhiteSpace(desc1)
                        ? page.Desc1Html
                        : page.Desc1Html + "<p>&nbsp;</p>" + desc1);
            }
        }

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Saad 2026-12-24: every tool page hero must be its own related real
    /// photo, admin-uploadable. The stored hero uploads were the animated
    /// illustrations, so clear them once (page hero + group hero) — the
    /// shipped real photo per tool (/uploads/tools-real/&lt;slug&gt;.webp,
    /// seeded from wwwroot) becomes the hero, and any later Admin hero
    /// or Tools-card upload wins again. Marker-guarded one-time.
    /// </summary>
    public static async Task ToolHeroReal20261224Async(AppDbContext db)
    {
        const string markerKey = "tools.hero-real.20261224.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var now = DateTime.UtcNow;
        var tools = new[]
        {
            (Url: "/bill-calculator", Group: "tools.bill", Alt: "Calculator and electricity bill on a desk"),
            (Url: "/peak-hours-guide", Group: "tools.peak", Alt: "Electricity pylons and city lights in the evening peak hours"),
            (Url: "/unit-rates-tariff", Group: "tools.tariff", Alt: "Electricity tariff rates and unit charges"),
            (Url: "/appliance-electricity-calculator", Group: "tools.appliance", Alt: "Kitchen appliances including a refrigerator"),
            (Url: "/solar-savings-calculator", Group: "tools.solar", Alt: "Rooftop solar panels in sunlight"),
            (Url: "/late-payment-surcharge-calculator", Group: "tools.surcharge", Alt: "Electricity bill payment and late surcharge"),
            (Url: "/meter-reading-calculator", Group: "tools.meter", Alt: "Electricity meter showing its reading"),
            (Url: "/find-your-disco", Group: "tools.finder", Alt: "City streets served by an electricity distribution company"),
            (Url: "/sanctioned-load-calculator", Group: "tools.load", Alt: "Home electrical load and appliances"),
            (Url: "/reference-number-validator", Group: "tools.reference", Alt: "Electricity bill reference number"),
            (Url: "/bill-comparison", Group: "tools.compare", Alt: "Two electricity bills being compared"),
        };

        async Task SetAsync(string group, string key, string value)
        {
            var row = await db.ContentSettings.FirstOrDefaultAsync(s => s.Group == group && s.Key == key);
            if (row is null)
            {
                db.ContentSettings.Add(new ContentSetting { Group = group, Key = key, Value = value, UpdatedAt = now });
            }
            else
            {
                row.Value = value;
                row.UpdatedAt = now;
            }
        }

        foreach (var tool in tools)
        {
            await SetAsync(ContentSettingsService.CmsPageGroup,
                ContentSettingsService.CmsKey(tool.Url, "hero"), "");
            await SetAsync(ContentSettingsService.CmsPageGroup,
                ContentSettingsService.CmsKey(tool.Url, "hero.alt"), tool.Alt);
            await SetAsync(tool.Group, "hero", "");
            await SetAsync(tool.Group, "hero.alt", tool.Alt);
        }

        db.ContentSettings.Add(new ContentSetting
        {
            Group = "brand",
            Key = markerKey,
            Value = "1",
            UpdatedAt = now,
        });
        await db.SaveChangesAsync();
    }

    private static BlogPost Guide(DateTime published, string title, string slug, string excerpt, string keywords, string body) =>
        new()
        {
            Title = title,
            Slug = slug,
            Excerpt = excerpt,
            Body = body.Trim(),
            MetaDescription = excerpt,
            MetaKeywords = keywords,
            IsPublished = true,
            PublishedAt = published,
            UpdatedAt = published
        };

    /// <summary>Saad 2026-12-27: AJKED now checks on this site (18-digit
    /// generic provider config). Update stored copy that still says the
    /// checker cannot handle AJK / links out to PITC. Marker-guarded.</summary>
    public static async Task AjkedChecker20261227Async(AppDbContext db)
    {
        const string markerKey = "ajked.checker.20261227.done";
        if (await db.ContentSettings.AnyAsync(s => s.Group == "brand" && s.Key == markerKey))
        {
            return;
        }

        var phrases = new (string Old, string New)[]
        {
            ("AJKED bills are on the official PITC portal with an 18-digit reference number. This site links you to that page because its checker uses the 14-digit mainland format.",
             "AJKED bills open here with the 18-digit reference number printed on your bill."),
            ("with guidance for K-Electric and AJKED", "AJKED and guidance for K-Electric"),
            ("guidance for K-Electric and AJKED", "AJKED and guidance for K-Electric"),
            ("AJK bills are on the official PITC portal with an 18-digit reference number, not the 14-digit mainland format.",
             "AJK bills check here with an 18-digit reference number, not the 14-digit mainland format."),
        };
        string Apply(string value)
        {
            foreach (var (oldValue, newValue) in phrases)
            {
                value = value.Replace(oldValue, newValue, StringComparison.Ordinal);
            }
            return value;
        }

        var now = DateTime.UtcNow;
        foreach (var row in await db.ContentSettings.ToListAsync())
        {
            var updated = Apply(row.Value);
            if (updated != row.Value) { row.Value = updated; row.UpdatedAt = now; }
        }
        foreach (var post in await db.BlogPosts.ToListAsync())
        {
            post.Body = Apply(post.Body ?? "");
            if (post.Heading is not null) post.Heading = Apply(post.Heading);
        }
        db.ContentSettings.Add(new ContentSetting { Group = "brand", Key = markerKey, Value = "1", UpdatedAt = now });
        await db.SaveChangesAsync();
    }

}
