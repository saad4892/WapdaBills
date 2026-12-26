namespace WapdaBill.Services;

/// <summary>
/// Per-provider SEO content for the DISCO landing pages. Titles and meta
/// descriptions follow the Phase 5 on-page plan (keyword sheet). PITC deep
/// links use the exact pattern the bill lookup itself uses
/// (PitcBillService: https://bill.pitc.com.pk/{slug}) — all 11 verified by
/// direct opens 7 Dec 2026, plus AJKED at /ajkbill. Official DISCO sites
/// were all verified by direct opens 7 Dec 2026 (fesco.com.pk, gepco.com.pk,
/// pesco.com.pk — NOT pesco.gov.pk — hazeco.com.pk, hesco.gov.pk,
/// sepco.com.pk, qesco.com.pk, tesco.gov.pk — NOT tesco.com.pk — and
/// ajked.gok.pk). No helpline numbers are invented: the universal helpline
/// 118 (free, SMS 8118) plus "printed on your bill" is the only helpline
/// wording used anywhere, except KE 99000 which ke.com.pk itself publishes.
/// </summary>
public sealed record DiscoSeoEntry(
    string Code,
    string SeoTitle,
    string SeoDescription,
    string PitcUrl,
    string? OfficialUrl,
    IReadOnlyList<FaqItem> Faqs,
    string? HelplineExtra = null);

public static class DiscoSeo
{
    private const string PitcPortal = "https://bill.pitc.com.pk";

    private static IReadOnlyList<FaqItem> PitcFaqs(string shortName) =>
    [
        new($"How do I check my {shortName} bill online?",
            $"Select {shortName} on this site, enter the 14-digit reference number from your paper bill (top left), and tap Check Bill. The live duplicate bill opens from the official PITC portal."),
        new($"Can I check my {shortName} bill without a reference number?",
            "Not on this checker, which needs the 14-digit reference number. A customer ID printed on the bill works on the official PITC portal. A CNIC number alone does not open a bill."),
        new($"Where do I find my {shortName} reference number?",
            "On the paper bill, top left — 14 digits, with a U or R letter beside it. If the letter is unclear, leave U selected; R is tried automatically.")
    ];

    public static readonly IReadOnlyList<DiscoSeoEntry> All =
    [
        new("lesco", "LESCO Bill Online Check",
            "Check your LESCO bill online by 14-digit reference number. Covers Lahore, Kasur, Sheikhupura, Nankana Sahib and Okara. Free duplicate bill.",
            PitcPortal + "/lescobill", "https://www.lesco.gov.pk", PitcFaqs("LESCO")),
        new("mepco", "MEPCO Bill Online Check",
            "Check your MEPCO bill online by 14-digit reference number. Covers Multan, Bahawalpur, Rahim Yar Khan and D.G. Khan. Free duplicate bill.",
            PitcPortal + "/mepcobill", "https://www.mepco.com.pk", PitcFaqs("MEPCO")),
        new("iesco", "IESCO Bill Online Check",
            "Check your IESCO bill online by 14-digit reference number. Covers Islamabad, Rawalpindi, Attock, Jhelum and Chakwal. Free duplicate bill.",
            PitcPortal + "/iescobill", "https://www.iesco.com.pk", PitcFaqs("IESCO")),
        new("fesco", "FESCO Bill Online Check",
            "Check your FESCO bill online by 14-digit reference number. Covers Faisalabad, Sargodha, Jhang and Toba Tek Singh. Free duplicate bill.",
            PitcPortal + "/fescobill", "https://www.fesco.com.pk", PitcFaqs("FESCO")),
        new("gepco", "GEPCO Bill Online Check",
            "Check your GEPCO bill online by 14-digit reference number. Covers Gujranwala, Sialkot, Gujrat and Narowal. Free duplicate bill.",
            PitcPortal + "/gepcobill", "https://www.gepco.com.pk", PitcFaqs("GEPCO")),
        new("pesco", "PESCO Bill Online Check",
            "Check your PESCO bill online by 14-digit reference number. Covers Peshawar, Mardan, Nowshera, Swabi and Kohat. Free duplicate bill.",
            PitcPortal + "/pescobill", "https://www.pesco.com.pk", PitcFaqs("PESCO")),
        new("hazeco", "HAZECO Bill Online Check",
            "Check your HAZECO bill online by 14-digit reference number. Covers Abbottabad, Mansehra, Haripur and Battagram. Free duplicate bill.",
            PitcPortal + "/hazecobill", "https://www.hazeco.com.pk", PitcFaqs("HAZECO")),
        new("tesco", "TESCO Bill Online Check",
            "Check your TESCO bill online by 14-digit reference number. Covers the merged tribal districts. Free duplicate bill.",
            PitcPortal + "/tescobill", "https://tesco.gov.pk", PitcFaqs("TESCO")),
        new("ke", "K-Electric Bill Online Check",
            "Check your K-Electric bill online with your 13-digit account number via KE Live or SMS 8119. Covers Karachi and adjoining areas.",
            "https://ke.com.pk/bills-e-payments/", "https://www.ke.com.pk",
            [
                new("How do I check my K-Electric bill online?",
                    "Use the 13-digit account number on the official K-Electric site (KE Live), or SMS BILL to 8119. K-Electric bills are not on the PITC portal."),
                new("Where is the K-Electric account number?",
                    "On the paper bill, printed as the 13-digit account number. The K-Electric 'know your bill' page shows where it sits on the bill."),
                new("Can I pay my K-Electric bill online?",
                    "Yes — through the K-Electric portal, bank apps, JazzCash or EasyPaisa, using the 13-digit account number. You can also get the bill on WhatsApp (0348-0000118) or by SMS 8119.")
            ],
            "K-Electric also lists 99000 for complaints and queries (ke.com.pk)."),
        new("hesco", "HESCO Bill Online Check",
            "Check your HESCO bill online by 14-digit reference number. Covers Hyderabad, Mirpurkhas, Thatta and Badin. Free duplicate bill.",
            PitcPortal + "/hescobill", "https://hesco.gov.pk", PitcFaqs("HESCO")),
        new("sepco", "SEPCO Bill Online Check",
            "Check your SEPCO bill online by 14-digit reference number. Covers Sukkur, Larkana, Jacobabad and Khairpur. Free duplicate bill.",
            PitcPortal + "/sepcobill", "https://www.sepco.com.pk", PitcFaqs("SEPCO")),
        new("qesco", "QESCO Bill Online Check",
            "Check your QESCO bill online by 14-digit reference number. Covers Quetta, Khuzdar, Turbat, Sibi and Zhob. Free duplicate bill.",
            PitcPortal + "/qescobill", "https://www.qesco.com.pk", PitcFaqs("QESCO")),
        new("ajked", "AJKED Bill Online Check",
            "Check your AJKED bill online here with the 18-digit reference number. Covers Azad Jammu and Kashmir. Free duplicate bill.",
            PitcPortal + "/ajkbill", "https://ajked.gok.pk",
            [
                new("Can I check my AJKED bill online?",
                    "Yes — enter the 18-digit reference number from your AJK bill (not the 14-digit format used by the mainland DISCOs), pick the U or R letter, press Check Bill, and the duplicate bill opens here from the official PITC record."),
                new("Where do I pay an AJKED bill?",
                    "You have 7 days to pay, through banks, the post office, Easypaisa, UBL Omni or HBL Konnect — the channels printed on the AJK bill itself."),
                new("Which areas does AJKED cover?",
                    "Azad Jammu and Kashmir. AJKED is a government department, not a DISCO, and its tariff is notified separately from the NEPRA uniform tariff.")
            ])
    ];

    public static DiscoSeoEntry? Find(string? code) =>
        string.IsNullOrWhiteSpace(code)
            ? null
            : All.FirstOrDefault(entry => string.Equals(entry.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Shared, honest helpline wording — no invented numbers.</summary>
    public const string HelplineNote =
        "The universal electricity complaint helpline is 118 (free; SMS 8118). Your DISCO's own helpline numbers are printed on your bill.";

    /// <summary>Shared, honest payment wording.</summary>
    public const string PaymentNote =
        "Pay the amount on your duplicate bill through your bank app, JazzCash, EasyPaisa, or the company's published payment channels. Keep the transaction ID until the next bill shows the payment.";

    /// <summary>Shared charges wording — no rates are quoted here.</summary>
    public const string ChargesNote =
        "Your bill includes more than energy charges — fuel price adjustment (FPA), quarterly tariff adjustment, GST and other surcharges. See the tariff overview for what each line means, and always verify the payable amount on your official duplicate bill.";
}
