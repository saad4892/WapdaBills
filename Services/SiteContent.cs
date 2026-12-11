namespace WapdaBill.Services;

public sealed record FaqItem(string Question, string Answer);

public sealed record ResourceLink(string Title, string Detail, string Href);

public static class SiteContent
{
    public static readonly IReadOnlyList<ResourceLink> Resources =
    [
        new("Bill check", "Open the latest duplicate bill with a 14-digit reference number.", "/"),
        new("Find number", "See where the reference number, customer ID, and U or R letter sit on a bill.", "/how-to-check-bill"),
        new("Company coverage", "Match Lahore, Multan, Peshawar, Karachi, and Quetta to the right company.", "/guides/which-disco-covers-your-city"),
        new("U and R code", "Why the small letter after the reference number changes the result.", "/guides/what-u-and-r-mean-on-a-bill"),
        new("FAQs", "Short answers on duplicate bills, customer IDs, and K-Electric.", "/faqs"),
        new("Office locations", "Headquarters city and service area for every distribution company.", "/offices"),
        new("AI Bill Assistant", "Ask Meter Dost about your bill, DISCO, or charges.", "/assistant"),
        new("Guides", "Longer notes on reading a bill and avoiding fake job offers.", "/guides")
    ];

    public static readonly IReadOnlyList<FaqItem> Faqs =
    [
        new("Where is the reference number?", "It is the 14-digit number at the top left of a paper bill. A letter, U or R, is printed beside it. The customer ID, when shown, sits just above the reference number."),
        new("Which company should I select?", "Select the distribution company printed on the bill. A number from one company will not open on another. Use Find Number and the coverage guide if you only know the city."),
        new("What if U does not open the bill?", "Try R, or leave U selected. This site asks for R automatically when U returns no bill."),
        new("Does this include K-Electric?", "No. Karachi’s K-Electric uses a 13-digit account number on ke.com.pk. The other companies on this site use the WAPDA reference number."),
        new("Can I pay with the duplicate bill?", "The duplicate is a copy of the bill already issued for that reference number. Banks and wallet apps usually accept the reference number itself."),
        new("How do I find the nearest office?", "The subdivision office is printed on the bill. The Offices page lists each company’s headquarters city and the districts it serves."),
        new("How do I spot a fake WAPDA job fee?", "A real distribution-company vacancy never asks for a fee before an official notice. Our guide 'How to spot a fake WAPDA job fee' lists the checks."),
        new("How long does a bill search take?", "The company portal usually answers in 10 to 20 seconds. Leave the page open until the bill appears.")
    ];

    public static readonly IReadOnlyList<FaqItem> HomeFaqs =
    [
        new(
            "How can I check my electricity bill online without a reference number?",
            "If the 14-digit reference number is missing, use the Consumer ID printed on the bill on the official PITC portal (bill.pitc.com.pk) — this site's checker needs the 14-digit reference number. If neither number is available, contact your DISCO helpline or subdivision office printed on a previous bill."),
        new(
            "What is the difference between Reference Number and Consumer ID?",
            "The reference number is a 14-digit account key used across most WAPDA/PITC DISCOs. The consumer ID (customer ID) is a shorter account number, usually 8–10 digits, shown near the top of the bill. This site's checker uses the 14-digit reference number; the consumer ID works on the official PITC portal."),
        new(
            "Can I pay my duplicate bill online via JazzCash or EasyPaisa?",
            "Yes. After you open the duplicate bill, pay the payable amount through JazzCash, EasyPaisa, bank apps, or your DISCO’s published payment channels using the same reference number. This website does not collect payments."),
        new(
            "When does the electricity peak hours rate apply in Pakistan?",
            "Peak (TOU) hours depend on your DISCO, meter type, and season. They are printed on time-of-use bills and company notices. Check the Peak Hours guide on this site, then confirm the schedule on your own bill before estimating charges."),
        new(
            "What should I do if my online bill is not updating?",
            "Wait for the billing cycle to close, re-check the DISCO and number, and try the U/R letter if you use a reference number. If the portal still shows an old bill, verify on the official company channel or ask your subdivision office—upstream systems sometimes lag by a day or two.")
    ];

    /// <summary>
    /// Shipped FAQs for the tool pages that carry their own FAQ section, keyed by
    /// the tool's ContentSettings group (e.g. "tools.meter"). These are the exact
    /// questions/answers previously hardcoded in the tool views; they are the
    /// fallback shown when the admin has not added page FAQs for that tool in
    /// Admin &rarr; Pages. A stored ContentSettings row (faq.1.q/.a, faq.2.q/.a)
    /// still overrides a shipped value.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<FaqItem>> ToolFaqs =
        new Dictionary<string, IReadOnlyList<FaqItem>>(StringComparer.Ordinal)
        {
            ["tools.meter"] =
            [
                new(
                    "Where do I find the previous reading?",
                    "On your last bill, in the meter reading section — the current reading of the previous month becomes the previous reading of this month."),
                new(
                    "What if my meter shows a lower number than last month?",
                    "A meter reading never goes down on its own. Either the numbers were read wrong, or the meter was replaced. Ask your DISCO office and do not pay a bill based on a wrong reading.")
            ],
            ["tools.appliance"] =
            [
                new(
                    "Why does my fridge not use 180 watts all day?",
                    "180 watts is the power while the compressor runs. The compressor switches on and off, so a fridge runs about 8 effective hours out of 24 — that is why the default is 8 hours a day, about 43 units a month."),
                new(
                    "My AC is 1.5 ton but the watts on its plate are different. Which number do I use?",
                    "Use the number on your own appliance's rating plate — it is always better than a typical value. Inverter ACs also use less once the room is cool, so their average watts are lower than the plate figure.")
            ],
            ["tools.compare"] =
            [
                new(
                    "My units went down but my bill went up. How?",
                    "Fixed charges apply every month regardless of usage, and the fuel price adjustment and quarterly adjustment change every month. A small drop in units can be wiped out by a higher adjustment — or the earlier bill may have been based on an estimated (low) reading."),
                new(
                    "What is the “effective rate per unit”?",
                    "The bill amount divided by the units. It is a simple way to see whether you are paying more per unit than before — because of a slab jump, not because the units went up.")
            ],
            ["tools.finder"] =
            [
                new(
                    "My city shows two companies. Which one is mine?",
                    "Look at the company name printed on your bill — that is the one. District boundaries sometimes overlap in the published coverage lists, so the bill is the final answer."),
                new(
                    "I live in Karachi. Which company is it?",
                    "Karachi is supplied by K-Electric. Its bills use a 13-digit account number, not the 14-digit reference number the other companies use.")
            ],
            ["tools.load"] =
            [
                new(
                    "Where is my sanctioned load written?",
                    "On your electricity bill, in the connection details — usually printed as “sanctioned load” in kW. Most homes have 1 to 5 kW."),
                new(
                    "Do I need sanctioned load for every appliance I own, even ones I rarely use?",
                    "The sanctioned load must cover the highest load you actually run at one time. An appliance you never run together with the rest does not need to be counted at full value — but if in doubt, count it, because running above your sanctioned load can damage the meter and the wiring.")
            ],
            ["tools.reference"] =
            [
                new(
                    "My number has 13 digits. Is it wrong?",
                    "A mainland DISCO reference number has exactly 14 digits. Count again — a digit is often missed when copying. AJK (AJKED) bills use a different format: 18 digits."),
                new(
                    "The format is right but the checker says “not found”. What now?",
                    "Check two things: the company you picked, and the U/R letter. A number from one company will not open under another. If both are right, the bill may not be uploaded yet — try again, or ask your DISCO office.")
            ],
            ["tools.solar"] =
            [
                new(
                    "Why is using solar myself worth more than exporting it?",
                    "Because every unit you use yourself replaces a unit you would buy at Rs 22 to Rs 47, while every unit you export earns only the NAEPP rate (Rs 8.13 per unit in Apr–Jun 2026). Running washing machines, pumps and geysers in the daytime pushes more of your solar into self-use."),
                new(
                    "Will my bill become zero with solar?",
                    "Almost never. Fixed charges still apply every month, and in winter the system makes far less than in summer, so you still buy units from the grid. Solar cuts the bill a lot — it rarely removes it.")
            ],
            ["tools.surcharge"] =
            [
                new(
                    "Is the surcharge charged every day I am late?",
                    "The rate does not grow day by day: it is 5% for the first 3 days after the due date, then 10%. Whether it is charged again if the bill stays unpaid into later months is not confirmed in the published rules — the amount printed on your bill is the one to pay. Either way, an unpaid bill can still be disconnected."),
                new(
                    "Why is the surcharge on my bill lower than this calculator says?",
                    "Because the official surcharge is worked out on the billed amount excluding government taxes and duties, without the fuel adjustment in most readings of the rule. This calculator uses the full bill amount you enter, so it is slightly high. The amount printed on your bill is the one to pay.")
            ]
        };

    public static string Headquarters(string code) => code switch
    {
        "lesco" => "Lahore",
        "gepco" => "Gujranwala",
        "fesco" => "Faisalabad",
        "iesco" => "Islamabad",
        "mepco" => "Multan",
        "hazeco" => "Abbottabad",
        "pesco" => "Peshawar",
        "tesco" => "Peshawar",
        "hesco" => "Hyderabad",
        "sepco" => "Sukkur",
        "qesco" => "Quetta",
        "ke" => "Karachi",
        _ => "Pakistan"
    };
}
