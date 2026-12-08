using WapdaBill.Models;

namespace WapdaBill.Services;

/// <summary>
/// The 7 new guides approved 2026-12-08 (keyword map §8). Seeded by
/// <see cref="ContentSeeder"/> as a missing-slug insert, so the live DB
/// gains exactly these 7 rows on the deploy restart (4 -&gt; 11 BlogPosts).
/// Bodies are the approved drafts in ~/workspace/seo-wapda-bills/guides-drafts/.
/// Titles/descriptions/H1s are the keyword-map values (Title = &lt;title&gt; tag,
/// Heading = on-page H1, MetaDescription = meta description).
/// </summary>
public static class GuideSeedData
{
    public static IReadOnlyList<BlogPost> NewGuides(DateTime now) =>
    [
        new()
        {
            Title = "How to Read Your Electricity Bill in Pakistan | WAPDA Bills",
            Heading = "How to read your electricity bill in Pakistan",
            Slug = "how-to-read-your-electricity-bill",
            Excerpt = "Read your Pakistan electricity bill line by line — meter reading, energy charges, FPA, QTA, taxes and the two totals — and spot mistakes.",
            MetaDescription = "Read your Pakistan electricity bill line by line: energy charges, FPA, QTA, taxes, duty and arrears — what each means and when to query it.",
            MetaKeywords = "how to read electricity bill Pakistan, LESCO bill explained, electricity bill charges Pakistan, FPA QTA GST, check electricity bill online",
            Body = """
            Your electricity bill is five blocks: who you are, how many units you used, what those units cost, the taxes on top, and how much to pay by when. Once you know what each block means, you can check the bill yourself — and catch the mistakes that cost people money, usually a wrong reading or a charge that should not be there.

            ## The five parts of your bill

            Most DISCO bills use the same PITC format. K-Electric uses a 13-digit account number instead, but the charges work the same way.

            - **Account details:** your name and address, the 14-digit reference number, the customer ID, the tariff category and your sanctioned load in kW. Most homes are residential tariff A-1. You need the reference number to [check your bill online](/how-to-check-bill).
            - **Meter reading block:** the previous reading, the current reading, the multiplying factor (MF) and the units billed. Check this part first, every month.
            - **Charges:** the cost of the units, the fixed charge, and the monthly and quarterly adjustments.
            - **Taxes and arrears:** GST, income tax if it applies, and any unpaid amount from earlier bills.
            - **Payment block:** the due date, the amount payable within the due date, and the higher amount payable after it.

            ## Check the meter reading first

            Most billing mistakes start here: a wrong reading inflates the units, and the units decide your slab rate.

            1. Find the previous reading and the current reading on the bill.
            2. Subtract the previous reading from the current reading, then multiply by the MF. For an ordinary home meter the MF is 1, so the units are simply current minus previous.
            3. Compare the printed current reading with your own meter today: if the printed reading is higher than your meter, it is wrong.
            4. Check the reading dates: a period much longer than a month packs extra days of use into one bill, which can push you into a higher slab.

            Many bills also print a photo of the meter. If it differs from the printed reading, keep the bill as evidence.

            ## Energy charges and fixed charges

            The energy charge is your units multiplied by the slab rate. Rates are set nationally by NEPRA in S.R.O. 279(I)/2026 and are the same for every DISCO and K-Electric. Protected rates (200 units or less in each of the last six months) are lower than unprotected rates. The full table is on the [unit rates and tariff](/unit-rates-tariff) page.

            The fixed charge is a monthly amount for each kW of your sanctioned load, paid even when you use very little electricity. Lifeline consumers (up to 100 units) pay no fixed charge.

            Check the two lines yourself: an unprotected home with a 1 kW load that used 250 units pays 250 × Rs 33.10 = Rs 8,275 in energy charges, plus Rs 350 fixed charge — Rs 8,625 before the adjustments and taxes below. Try your own numbers in the [bill calculator](/bill-calculator).

            ## FPA and QTA: the lines that change every month

            Two lines are set by NEPRA and change regularly, which is why the same units can cost a different amount in different months.

            **FPA (fuel price adjustment, also written FCA)** is set every month. It passes on the gap between the fuel cost built into the tariff and what plants actually spent, for units used about two months earlier. It can be negative — a relief rather than a charge. On November 2026 bills it was Rs 2.3673 per unit, for fuel used in September 2026. The December 2026 FCA had not been decided when this guide was written.

            **QTA (quarterly tariff adjustment)** is set every three months and covers capacity and distribution costs. It was Rs 0.5194 per unit on September to November 2026 bills, and Rs 1.1948 per unit on December 2026 to February 2027 bills. Check the current figures on the [unit rates and tariff](/unit-rates-tariff) page.

            ## Taxes and surcharges

            On top of the charges above, a home bill carries taxes and one surcharge.

            - **GST:** 18% general sales tax, charged on the energy charge, fixed charge and adjustments.
            - **FC surcharge:** a per-unit financing cost surcharge that pays for power-sector debt. Protected consumers pay a lower rate per unit than unprotected consumers.
            - **Income tax:** 7.5% advance income tax, but only when the monthly bill is Rs 25,000 or more, and only if the name on the connection is not on FBR's Active Taxpayers List. If you are on the list, this line should be zero.
            - **Late payment surcharge:** 5% if you pay in full within 3 days after the due date, and 10% from day 4, worked out on the billed amount without taxes and duties. Pay by the due date and you pay nothing extra.
            - **Extra tax and further tax:** these apply to commercial and industrial connections, not to homes. If they appear on a home bill, query it.

            **Two charges that are gone:** the Rs 35 TV (PTV) fee and electricity duty were both removed from bills from July 2025. If either line still shows an amount, raise it with your DISCO.

            ## If something looks wrong

            Work through the bill in this order, and keep the paper bill or a photo of it at each step.

            1. Recheck the reading against your own meter, as above. A wrong reading is the most common error and the easiest to prove.
            2. Recheck the energy charge and fixed charge against the slab rates on the [unit rates and tariff](/unit-rates-tariff) page, or with the [bill calculator](/bill-calculator).
            3. Check whether the TV fee or electricity duty is still being charged, and whether income tax was charged on a bill under Rs 25,000 or while you are on the Active Taxpayers List.
            4. Call the helpline on 118 (free; SMS 8118) or visit the sub-division office named on your bill. If the problem is not fixed, raise a tracked complaint through the [PITC complaint system](https://ccms.pitc.com.pk/complaint), searching by your 14-digit reference number. The [complaint helpline](/complaint-helpline) page has the full route.

            Keep your last six bills: their units decide whether you qualify for protected rates.

            ## Frequently asked questions

            **Why is my bill higher when I used the same units as last month?**

            The fuel adjustment (FPA) and quarterly adjustment (QTA) change regularly. Crossing 200 units in one month can also move you to unprotected rates, raising the charge on every unit.

            **What is FPA on my bill?**

            Fuel price adjustment. NEPRA sets it monthly from the actual cost of the fuel used to generate electricity about two months earlier. It is charged per unit, and it can be negative.

            **Why is GST charged on the whole bill and not just the units?**

            GST at 18% applies to the energy charge, fixed charge and adjustments together, not to the units alone.

            **Do I still pay the Rs 35 TV fee?**

            No. The TV fee was removed from electricity bills from July 2025. If it appears on a current bill, raise it with your DISCO.

            **How do I check my bill online?**

            Use the [official PITC bill portal](https://bill.pitc.com.pk), select your DISCO and enter your 14-digit reference number (K-Electric: 13-digit account number). The steps are on the [how to check your bill](/how-to-check-bill) page.
            """,
            IsPublished = true,
            PublishedAt = now,
            UpdatedAt = now
        },
        new()
        {
            Title = "Protected vs Unprotected Consumers | WAPDA Bills",
            Heading = "Protected vs unprotected consumers",
            Slug = "protected-vs-unprotected-consumers",
            Excerpt = "Protected means 200 units or less in each of the last six months. Cross 200 once and the whole bill jumps to unprotected rates.",
            MetaDescription = "Protected vs unprotected electricity consumers in Pakistan: the 200-unit rule, slab rates and what happens when you cross 200 units.",
            MetaKeywords = "protected vs unprotected consumers, protected consumer 200 units, unprotected tariff Pakistan, 200 unit rule electricity bill, NEPRA protected consumers",
            Body = """
            A protected consumer pays far less for the same electricity than an unprotected one. The rule is single: you are protected only if you used 200 units or less in each of the last six months. Use 201 units in any one month and the whole bill — every unit, not just the extra one — is charged at the higher unprotected rate.

            ## What protected means: the 200-unit rule

            Protected status is decided by your last six bills, month by month. It is not an average: five months at 100 units do not cancel out one month at 250.

            - **The rule:** 200 units or less in each of the last six months.
            - **Who it covers:** residential (tariff A-1) homes on an ordinary meter, with a sanctioned load under 5 kW.
            - **What protected pays:** Rs 10.54 per unit for the first 100 units and Rs 13.01 per unit for units 101 to 200. Protected consumers are the only ones who get the previous-slab benefit, so the first 100 units stay at the lower rate.
            - **Fixed charges:** Rs 200 per kW per month up to 100 units, Rs 300 per kW per month for 101 to 200 units.
            - **Lifeline is separate:** homes using up to 100 units a month fall under lifeline rates (Rs 3.95 up to 50 units, Rs 7.74 for 51 to 100), with no fixed charge. Lifeline is not the same as protected.

            The full rate table is on the [unit rates and tariff](/unit-rates-tariff) page. Rates come from the national residential tariff in S.R.O. 279(I)/2026 (NEPRA decision 11 February 2026), the same for every DISCO and K-Electric.

            ## What happens the month you cross 200 units

            The change is immediate and applies to the whole bill — there is no gradual step up.

            The month you use 201 units, you are unprotected for that bill. All 201 units are charged at the unprotected 201–300 slab rate of Rs 33.10 per unit — not 200 units at the protected rate plus one unit at a higher rate. Your fixed charge moves to the unprotected slab as well (Rs 350 per kW for 201–300 units), and the per-unit FC surcharge is higher for unprotected consumers than for protected ones.

            This is why a bill can jump sharply when usage barely rises: one extra unit reprices every unit you used that month. The worked example below puts numbers on it.

            ## How protection is lost and regained

            Losing protection is instant. Getting it back takes six months of discipline.

            1. **The month you cross 200 units:** that bill is unprotected. If you used 230 units in June, the June bill is unprotected.
            2. **The next six bills stay unprotected, even if your use drops back below 200.** Use 180 units in July, August, September, October, November and December, and every one of those bills is still charged at unprotected rates.
            3. **Protection returns only after six straight months at 200 units or less.** If all six months stay at or below 200, the following bill is protected again.
            4. **One more month over 200 restarts the count.** Cross 200 again during those six months and you start the six-month wait from the beginning.

            In short, a single month over 200 costs you the protected rate for that month plus the next six bills.

            To check where you stand, look at the units on your last six bills — or check them online through the [how to check your bill](/how-to-check-bill) page — and count back six months. If any one is over 200, you are unprotected until you have six in a row at or below 200.

            ## What it does to your bill: a worked example

            Take the same home in each case: a 1 kW sanctioned load. These figures are energy charge plus fixed charge only — before the fuel adjustment, quarterly adjustment, FC surcharge and GST.

            - **Protected, 200 units:** 100 × Rs 10.54 + 100 × Rs 13.01 = Rs 2,355 in energy charges, plus Rs 300 fixed charge. Base total: **Rs 2,655**.
            - **Unprotected, 200 units:** the same 200 units, but the home crossed 200 in an earlier month within the last six. 200 × Rs 28.91 = Rs 5,782 in energy charges, plus Rs 300 fixed charge. Base total: **Rs 6,082** — Rs 3,427 more than the protected bill for exactly the same use.
            - **Unprotected, 201 units:** 201 × Rs 33.10 = Rs 6,653.10 in energy charges, plus Rs 350 fixed charge. Base total: **Rs 7,003.10** — Rs 4,348.10 more than the protected 200-unit bill, for one extra unit.

            The real gap is bigger, because the FC surcharge and 18% GST are charged on top of the higher amount. Estimate your own bill with the [bill calculator](/bill-calculator).

            ## How to stay protected

            Staying under 200 units is the only way to keep the protected rate.

            - **Watch the meter mid-month.** Read it halfway through the billing period; if you are already near 120 units, heavy use in the second half will push you over 200.
            - **Move big jobs to next month when you are close to the line.** If you are at 190 units with a week to go, doing the extra washing next month can be worth thousands of rupees.
            - **Count the air conditioner honestly.** An AC running daily will almost always push a home over 200 units. If you run one, budget for unprotected rates rather than hoping the bill stays protected.
            - **Keep a six-month record.** Note the units from each bill. One month you forgot about is the month that costs you protection.

            If you do cross 200, start the six-month count at once: keep every following month at or below 200, and use the [bill calculator](/bill-calculator) to budget for unprotected bills in the meantime. For time-of-use meters, the [peak hours guide](/peak-hours-guide) explains when electricity costs most.

            ## Frequently asked questions

            **Does one month over 200 units ruin protected status forever?**

            No. You lose it for that bill and the next six bills, then it returns — but only if all six months stay at 200 units or less. One more month over 200 restarts the wait.

            **Is protected status based on the average of six months?**

            No. It is 200 units or less in each of the last six months. A low average does not help if any single month went over 200.

            **Are lifeline consumers the same as protected consumers?**

            No. Lifeline is a separate category for homes using up to 100 units a month, at Rs 3.95 per unit up to 50 units and Rs 7.74 for 51 to 100 units, with no fixed charge. Protected rates apply from 1 to 200 units.

            **Does the 200-unit rule apply to K-Electric customers too?**

            Yes. The residential tariff is uniform across Pakistan under S.R.O. 279(I)/2026, so the same protected and unprotected rates and the same 200-unit rule apply to K-Electric as to the DISCOs.

            **What if my sanctioned load is above 5 kW?**

            Protected rates are for domestic connections under 5 kW. Above that, the protected category does not apply — check the rate for your load on the [unit rates and tariff](/unit-rates-tariff) page.
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-1),
            UpdatedAt = now.AddMinutes(-1)
        },
        new()
        {
            Title = "Check Bill Without Reference Number | WAPDA Bills",
            Heading = "Check your bill without a reference number",
            Slug = "check-bill-without-reference-number",
            Excerpt = "Lost your 14-digit reference number? Use the customer ID printed on any old bill to open your latest bill on the official PITC portal — no CNIC needed.",
            MetaDescription = "Can you check your electricity bill without a reference number? Use your customer ID on the PITC portal — CNIC alone does not work. Steps inside.",
            MetaKeywords = "check bill without reference number, electricity bill without reference number, customer ID bill check, PITC customer ID, duplicate bill without reference number",
            Body = """
            Yes, you can check your electricity bill without a reference number. The official PITC portal lets you search by **customer ID** instead. The customer ID is printed on every old bill for your connection, in the same box as the reference number.

            What you cannot do is search by CNIC. The PITC portal has no CNIC search, and it does not accept a name, address or meter number either. If you have no old bill at all, read the section below on recovering your number first.

            ## Check your bill with your customer ID

            The portal page for each distribution company offers two search options side by side: **Reference No** and **Customer ID**. Either one opens the same bill.

            1. Open your company's page on the official PITC portal at [bill.pitc.com.pk](https://bill.pitc.com.pk) — for example, LESCO customers use the LESCO page, MEPCO customers the MEPCO page. If you are not sure which company covers your area, see [which DISCO covers your city](/guides/which-disco-covers-your-city).
            2. On the search form, select the **Customer ID** tab next to Reference No.
            3. Type your customer ID exactly as printed on your bill, digits only, with no spaces or dashes.
            4. Type the code shown in the image (the CAPTCHA) and submit.
            5. Your latest bill will open. Check that the name and address shown match your connection before you download or print it.

            If the portal rejects the number, check every digit again — a single wrong digit is the most common cause. If it still fails, try the reference number instead, or use the recovery steps below.

            ## Where to find your customer ID

            Take any old bill for the same connection — any month will do. Look at the consumer details box at the top of the bill, near your name and address. The customer ID is printed there, directly below the reference number.

            It is also printed again in the payment block at the foot of the bill, beside the barcode. So if the top of an old bill is torn or faded, check the bottom.

            The customer ID belongs to your connection, so it stays the same from month to month, just like the reference number. Once you find it, write it down somewhere safe — a note on your phone is enough — so you never have to hunt for an old bill again.

            ## If you have no old bill at all

            If every paper bill is lost, you can still recover your number from a payment record:

            - Check an old payment receipt — a bank receipt, or a JazzCash or Easypaisa payment record, shows the reference number for the connection you paid.
            - Check your bank app's bill-payment history for a past electricity payment.
            - Call the free universal helpline **118** with your name and address and ask for your reference number.
            - Visit your DISCO's sub-division office or customer service centre with your name and address and ask them to look up your connection and give you the number.

            Any one of these gives you the reference number, and with it you can check your bill in the normal way. For the full step-by-step, see [how to check your bill](/how-to-check-bill) and [how to find an electricity reference number](/guides/how-to-find-an-electricity-reference-number).

            ## What does not work

            Be clear about what the portal cannot do, so you do not waste time on it:

            - **CNIC number:** there is no CNIC search on the PITC portal. Your CNIC proves who you are at a DISCO office, but it will not open a bill online.
            - **Name or address:** the portal cannot find a bill from a name or an address.
            - **Meter number:** the number printed on the physical meter is not the same as the reference number or the customer ID, and it cannot be used to search.

            Also be careful where you search. Only use the official portal at [bill.pitc.com.pk](https://bill.pitc.com.pk). Copycat sites with similar names exist, and their check buttons do not fetch real bills.

            ## K-Electric and AJKED are different

            Karachi and Azad Kashmir do not follow the same pattern as the 11 mainland DISCOs:

            - **K-Electric (Karachi):** K-Electric is not on the PITC portal at all. Its bills are checked with a **13-digit account number** on KE's own website or app. The customer ID method on this page does not apply to KE.
            - **AJKED (Azad Jammu and Kashmir):** AJKED is on the PITC portal, but its reference number is **18 digits**, not 14, and its page asks you to choose U or R after entering the digits. Use the 18-digit reference number printed on your AJKED bill.

            ## Frequently asked questions

            **Can I check my bill with my CNIC number?**

            No. The PITC portal searches by 14-digit reference number or customer ID only. There is no CNIC search.

            **Is the customer ID the same as the reference number?**

            No, they are two different numbers printed on the same bill. The reference number has 14 digits; the customer ID is shorter and is printed directly below it. Either one opens the same bill on the PITC portal.

            **I have my meter number. Can I use that instead?**

            No. The meter number identifies the physical meter, not your billing account, and the portal does not accept it.

            **The portal says my customer ID is not found. What now?**

            First, retype it carefully — digits only, no spaces. Then try the reference number from the same bill. If both fail, the connection record may have a problem on the DISCO side; call **118** or take the bill to your sub-division office and ask them to check it.

            **Can I use the customer ID to pay my bill too?**

            Your bank or wallet app will normally ask for the 14-digit reference number for payment. Use the customer ID to view the bill, then copy the reference number from it for payment.

            **Does the customer ID change every month?**

            No. It is tied to your connection, so it stays the same on every bill.
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-2),
            UpdatedAt = now.AddMinutes(-2)
        },
        new()
        {
            Title = "Overbilling? Correct Your Electricity Bill | WAPDA Bills",
            Heading = "Overbilling? Correct your electricity bill",
            Slug = "overbilling-and-bill-correction",
            Excerpt = "Bill higher than it should be? Check the meter reading, the units and the slab first, then raise a correction with your DISCO through 118 or the PITC complaint portal.",
            MetaDescription = "Your electricity bill looks too high? Check meter readings, estimated bills and slab errors, then raise a correction with your DISCO or PITC CCMS.",
            MetaKeywords = "overbilling electricity bill Pakistan, wrong electricity bill, bill correction, high electricity bill, meter reading wrong, estimated bill, PITC complaint, CCMS complaint",
            Body = """
            If your electricity bill looks too high, do not just pay it and forget it. Most overbilling has one of a few clear causes — a wrong meter reading, an estimated bill, or the wrong tariff slab — and each one can be checked in a few minutes at home. Once you know what is wrong, you can ask your DISCO to correct it.

            ## Check the bill yourself first

            Do these four checks before you call anyone:

            1. **Photograph your meter today.** Take a clear photo showing the full reading and the meter number. Your phone records the date and time automatically, which is useful evidence later.
            2. **Compare readings.** On your bill, find the current reading and the previous reading. Billed units should equal current reading minus previous reading. Now look at your meter: the reading on your meter today should be higher than the current reading on the bill, but not by a large amount. If the bill's reading is already higher than what your meter shows now, the reading is wrong.
            3. **Count the billing days.** Look at the reading date and the previous reading date on the bill. A normal billing month is about 30 days. If the gap is clearly longer — for example 35 to 40 days — extra days of usage have been pushed into this one bill.
            4. **Compare with last year.** Your bill shows your units for the last 12 months. A sudden jump with no new appliance, no extra guests and no season change points to a reading error, an estimated bill or a faulty meter.

            Keep the bill and the meter photo together. You will need both when you complain.

            ## The most common reasons a bill is too high

            **Estimated (average) bill.** If the meter reader could not reach your meter — locked gate, no one home, meter not readable — the DISCO may bill you on an estimate based on your past average use instead of an actual reading. The bill may show the reading as estimated or average rather than actual. Estimated units are often too high, and they can also push you into a more expensive slab.

            **Wrong meter reading.** A reader can type a digit wrong, or read the meter incorrectly. Even one wrong digit can add hundreds of units. This is the easiest error to prove: your meter photo shows the true reading.

            **Wrong slab or wrong category.** You may have been billed at the unprotected rate when you should be protected. The protected rate applies only when you used **200 units or less in each of the last six months** — one month over 200 loses the protected rate until you have six straight months at or below 200 again. A bill can also show the wrong category, for example a domestic connection billed as commercial. Check the category printed on your bill.

            **Faulty meter.** A meter that runs fast records more units than you used. If your units jumped sharply with no change in usage, ask for a meter accuracy test (see below).

            **Charges that no longer apply.** The TV fee of Rs 35 per month and electricity duty were both **removed from bills from July 2025**. If either still appears on your bill, that is an error — raise it with your DISCO.

            ## Check the maths yourself

            Do not trust the total — work it out:

            - **Units:** current reading minus previous reading. Compare the result with the units printed on the bill.
            - **Energy charge:** multiply the units by the rate for your slab. For example, under the residential tariff notified in S.R.O. 279(I)/2026, the unprotected rate for 101 to 200 units is Rs 22.44 per unit. Work out the full amount with our [bill calculator](/bill-calculator) or check every slab on the [unit rates and tariff](/unit-rates-tariff) page.

            If your own calculation is much lower than the billed amount, you have a clear case for a correction.

            ## How to ask for a correction

            Take your complaint up in this order, and keep a copy of everything you submit:

            1. **Call 118.** The universal electricity helpline is free and works for every DISCO. Explain what is wrong, give your 14-digit reference number, and keep the complaint number they give you.
            2. **Or complain online through CCMS.** The PITC Customer Complaint Management System is at [ccms.pitc.com.pk/complaint](https://ccms.pitc.com.pk/complaint). It finds your connection by your 14-digit reference number or your 12-digit mobile number (starting with 92). Submit the complaint and keep the reference it gives you.
            3. **Visit your sub-division office.** If the helpline or online complaint does not fix it, go to your DISCO's sub-division office and ask for the Sub-Divisional Officer (SDO) or the customer service centre. Take your bill, your meter photo and your complaint number. Ask in writing for a revised bill, and keep a stamped copy or receipt of your application.
            4. **Ask for a meter test if the meter is suspect.** If you believe the meter itself is running fast, ask for a meter accuracy test. If the meter is found faulty, ask for the past bills to be adjusted.

            For the helpline and complaint details in one place, see [complaint helpline](/complaint-helpline).

            ## If the DISCO does not fix it

            If your DISCO does not resolve the complaint, escalate it to **NEPRA**, the regulator for the electricity sector. NEPRA can direct a DISCO to correct a bill. Raise the matter with NEPRA only after you have already complained to the DISCO and kept your complaint number and copies — the DISCO step comes first.

            ## Frequently asked questions

            **Should I pay a bill I am disputing?**

            Do not decide this on your own. Ask the 118 helpline or your DISCO office what to pay while the complaint is open, and do it before the due date on the bill. Paying does not mean you accept the bill as correct.

            **My bill shows the same units as last month. Is that an estimate?**

            Possibly. If the reader did not visit, the bill is often based on your past average, which can repeat last month's units. Check whether the reading on the bill is marked as estimated or average, and compare it with your meter.

            **I lost my protected status after one high bill. Why?**

            Protected status needs 200 units or less in **each** of the last six months, not on average. One month over 200 makes that bill unprotected, and you stay unprotected until you have six straight months at or below 200 again. If that one high month was itself a billing error, getting it corrected can restore your status.

            **Can I complain without a reference number?**

            Yes, through CCMS — the online form accepts your 12-digit mobile number (starting with 92) instead. If you have lost your reference number, see our guide on [checking your bill without a reference number](/guides/check-bill-without-reference-number).

            **The TV fee or electricity duty is still on my bill. What should I do?**

            Raise it as a billing error. The TV fee and electricity duty were both removed from bills from July 2025, so neither should appear on a current bill.

            **How do I prove the reading is wrong?**

            A dated photo of your meter showing a lower reading than the one printed on your bill is the strongest proof. Take it as soon as you notice the problem.
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-3),
            UpdatedAt = now.AddMinutes(-3)
        },
        new()
        {
            Title = "Electricity Bill Installment Plan Pakistan | WAPDA Bills",
            Heading = "Electricity bill installment plan",
            Slug = "electricity-bill-installment-plan",
            Excerpt = "A large electricity bill can be split into installments, but your DISCO decides. Who qualifies, what it costs, and how to apply.",
            MetaDescription = "Pay a large electricity bill in installments: who qualifies, how to apply at your DISCO office, and what happens to late surcharges.",
            MetaKeywords = "electricity bill installment plan Pakistan, pay electricity bill in installments, LESCO bill installment, IESCO bill installment, NEPRA installment rules, electricity bill arrears installments",
            Body = """
            If your electricity bill is too large to pay in one go, you can ask your distribution company (DISCO) to split it into installments. There is no online form for this and no automatic right to it — you ask at your DISCO office, and the DISCO decides. This guide explains the rules, the cost, and what to ask for.

            ## Can you pay an electricity bill in installments?

            Yes, you can ask. NEPRA's Consumer Service Manual — the rule book the regulator sent to all 11 government DISCOs and K-Electric in November 2025 — says a DISCO may allow installments or extend the due date. The word that matters is "may". The company decides each case on its own, and it can say no.

            Ask before the due date printed on the bill, at the sub-division office or customer service centre named on it. Take the bill so staff can find your account. After the due date, the late payment surcharge is already added and your request is much harder to make.

            ## This month's bill or old arrears? The rules are different

            There are two different situations, and the rules are not the same for both.

            NEPRA's manual (clause 6.8.2) covers splitting the current month's bill. But IESCO and LESCO say in their own published FAQs that installments are not given on the running bill — only on arrears, the unpaid dues from earlier months. So in practice, at those two companies, installments are for arrears, not for this month's bill.

            Other DISCOs have not published their position. Ask your own sub-division office whether it will split the current bill or only arrears.

            One thing to do first: check that the amount you owe is actually right. If arrears look wrong — for example, a payment you already made is missing — get the bill corrected before you ask for installments. IESCO's FAQ says wrongly added arrears can be corrected by showing your previous bill's bank receipt at the sub-division, a customer service centre, or the bank branch when you pay.

            ## What installments cost: markup and late surcharge

            For a current bill split under NEPRA's manual: the first installment carries no markup and no late payment surcharge if you pay it by the due date. The rest carry markup at 14% a year, worked out pro rata — only for the time each part is still unpaid.

            If the DISCO extends your due date instead of splitting the bill, no late payment surcharge is charged for the extension (clause 6.8.1). If you only need a few extra days, asking for an extension is the simpler request.

            For arrears, the cost is different. IESCO's FAQ says that whenever arrears are allowed to be paid in installments, interest is charged at the prevailing bank rates. The rate is set by the office, so ask for the exact figure before you agree. Do not assume the 14% figure applies to arrears — that is the NEPRA rule for a current bill split.

            Whatever is agreed, the DISCO must issue a new computerised bill showing the installments (clause 6.8.4). Do not pay on the basis of a verbal promise. Without the new bill, the original bill and its due date still stand, and the surcharge will be added if you miss it.

            ## How to apply

            1. Check your bill first and work out what you actually owe, including any arrears. If you need to find your bill, see [how to check your bill](/how-to-check-bill).
            2. Go to your sub-division office before the due date. Your sub-division is printed on the bill.
            3. Say clearly whether you are asking about the current bill or about arrears. The answer may be different.
            4. Write a short application if the office asks for one. State your reference number, the amount, the reason you cannot pay in full, and how many installments you are asking for.
            5. If the plan is for arrears, expect to sign a written undertaking. You promise to pay the installment bills together with your current bills, regularly.
            6. Collect the new computerised installment bill and check the amounts and the dates on it before you leave.
            7. Pay the first installment by the due date. That is what keeps it free of markup and surcharge.

            Take your latest bill and your CNIC. The manual lists no documents for this request, so ask the office what else it needs.

            ## Who approves it, and how many installments?

            IESCO's published FAQ ties each officer to an arrears amount and a maximum number of equal monthly installments, for general connections. LESCO's FAQ carries the same ladder.

            - Arrears of Rs 2,000: the SDO (sub-division officer) can allow up to 3 equal monthly installments.
            - Arrears of Rs 10,000: the XEN (executive engineer, division) can allow up to 3 equal monthly installments.
            - Arrears of Rs 100,000: the SE (superintending engineer, circle) can allow up to 4 equal monthly installments.
            - Larger arrears: only the CEO can allow up to 6 equal monthly installments.

            These powers are used only in genuine and deserving cases, and only where you have not defaulted in the last six months. The undertaking also says you will not ask for installments on the same dues again.

            No ladder has been published for the other DISCOs. Start at your sub-division office — the SDO is the first officer to ask.

            ## If your supply was cut off for non-payment

            A connection cut off for non-payment is restored only after the dues are cleared, or after installments are allowed on them. IESCO's FAQ describes the process: you sign a written undertaking on stamped paper, saying that until the arrears are cleared in full, along with your current consumption charges, your premises can be disconnected at once if you miss any installment or any current bill.

            The reconnection order is approved by the Customer Services Officer. A fresh security deposit is also payable, at the current rates, and you sign a fresh agreement. Supply is restored only after you pay the first installment and complete the other formalities.

            ## Questions about electricity bill installments

            **Can I apply for installments online?**

            No official online route for installments was found. Apply in person at your DISCO office. The PITC complaint portal at [ccms.pitc.com.pk/complaint](https://ccms.pitc.com.pk/complaint) is for complaints, not for installment requests.

            **Can I ask for installments more than once?**

            This could not be verified. Older rules limited installments to once in a financial year, but the revised 2025 manual's position is unconfirmed — ask your DISCO directly.

            **Will an installment plan stop my disconnection?**

            Only if the DISCO allows the plan and you pay every part on time. Missing an installment or a current bill can lead to disconnection.

            **Does an installment plan remove a late surcharge already on my bill?**

            Not automatically. The no-surcharge rule covers the first installment of a current bill split, paid by the due date. A surcharge already added to arrears is for the officer handling your case — ask before you sign.

            **What if my request is refused?**

            Ask for the reason. If the bill itself is wrong, raise a correction or complaint instead — see [how to complain about your electricity bill](/complaint-helpline). You can also call the free helpline 118 or send an SMS to 8118.
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-4),
            UpdatedAt = now.AddMinutes(-4)
        },
        new()
        {
            Title = "New Electricity Connection in Pakistan | WAPDA Bills",
            Heading = "New electricity connection in Pakistan",
            Slug = "new-electricity-connection-pakistan",
            Excerpt = "Apply for a new electricity connection online on the ENC portal, get a demand notice, pay it, and the meter is installed. Documents and steps inside.",
            MetaDescription = "Apply for a new electricity connection in Pakistan: documents, demand notice, meter installation and timelines — step by step.",
            MetaKeywords = "new electricity connection Pakistan, apply new electricity meter online, ENC portal, electricity demand notice, new meter connection documents, K-Electric new connection",
            Body = """
            A new electricity connection in Pakistan is applied for online, through the government's ENC portal — except in Karachi, where K-Electric runs its own process. You apply, the company surveys your site, issues a demand notice, you pay it, and the meter is installed.

            ## Which portal to use for your company

            Find which company supplies your area first — see [which DISCO covers your city](/guides/which-disco-covers-your-city) — then use the right portal:

            - LESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, TESCO and HAZECO: apply on the ENC portal at [enc.com.pk](https://enc.com.pk).
            - IESCO (Islamabad and nearby areas): use [iesco.enc.com.pk](http://iesco.enc.com.pk).
            - FESCO (Faisalabad region): use [fesco.enc.com.pk](http://fesco.enc.com.pk).
            - MEPCO (Multan region): use the MEPCO Smart App or e-OPS, or visit your nearest customer facilitation centre. The ENC portal itself directs MEPCO customers to the app.
            - K-Electric (Karachi): a different process, covered in the section below. K-Electric is not on the ENC portal.

            The application form and the supply contract, in English and Urdu, are free at every sub-division, division and circle office.

            ## Documents you need

            For an ordinary home connection, NEPRA's Consumer Service Manual (clause 2.3) lists the following. Prepare clear scanned copies first.

            - Attested copies of the CNIC of the applicant and of one witness. If you are a tenant, the owner's CNIC is also needed.
            - Proof of ownership, such as a registry, sale deed or allotment letter. The company decides which ownership papers it accepts. A connection is not proof of ownership.
            - An affidavit on Rs 50 stamp paper: no connection existed here before, you will pay any old dues found later, and you are not a defaulter elsewhere.
            - A wiring test report from the Electric Inspector or an authorised wiring contractor, confirming your wiring meets safety standards.
            - A nearby neighbour's electricity bill, for reference. The ENC portal asks for this.
            - If you are a tenant: the owner's NOC, plus the owner's own affidavit on Rs 50 stamp paper covering a tenant's default.
            - An approved building map or civic NOC is not needed inside approved housing societies, and the requirement can be relaxed in rural areas.

            For a commercial or industrial connection, extra papers are asked for, such as a business registration certificate, an NTN certificate and a load schedule. Check the portal for your category — the list differs by type.

            ## How to apply, step by step

            1. Open the right portal for your company and choose Apply. Select your DISCO and district, then the connection type — domestic, commercial, industrial or agricultural — and the load you need in kilowatts.
            2. Fill in your details and the premises address. Enter the load honestly, based on the appliances you plan to use.
            3. Upload the scanned documents listed above and submit the application.
            4. Save the tracking number you are given. Every later step uses it, including tracking and printing the demand notice.
            5. Print your application form from the portal and keep a copy.
            6. The company surveys the site and checks the wiring test report. Who sanctions it depends on load: 1 to 15 kW, the SDO or Assistant Manager; 16 to 70 kW, the Divisional Manager or XEN; above 70 kW, the Manager or Superintending Engineer.
            7. Once the application is approved, the company issues a demand notice. Print it from the portal using your tracking number.
            8. Pay the demand notice at the bank named on it, or online. Keep the payment proof, and upload the paid demand notice on the portal if it asks for it.
            9. The meter is installed after your payment is confirmed, and the connection is energised.

            Track the application on the same portal with your tracking number. If a step stalls, take the number to your sub-division office, or call the free helpline 118.

            ## The demand notice and what you pay

            The demand notice is the bill for getting connected. It lists the connection charges and the security deposit. Pay only the amount written on the demand notice itself, through the bank or channel named on it. Nothing outside the demand notice is part of the process, and you should never pay extra money to anyone to speed it up.

            NEPRA's manual says the demand notice may also be paid in installments, on request, with no markup (clause 2.4). If the full amount is difficult, ask the office about this when the notice is issued.

            The amount depends on your load and on how far your premises is from the nearest pole or transformer. It varies from case to case, so no fixed fee is given here — the demand notice itself is the only figure that matters.

            ## How long it takes

            NEPRA's manual sets time limits for connections, and they depend on the load. For an ordinary home connection of up to 15 kW, the connection should be energised within 20 days of full payment of the demand notice. For a larger connection of 16 to 70 kW, the limit is 34 days. Counting from registration, the whole process is generally about 30 days.

            These are the limits in the manual, not a promise for every case. If the time limit passes, follow up with your tracking number at the sub-division office, or call 118.

            ## If you are in Karachi: K-Electric

            K-Electric is not on the ENC portal. It runs its own new-connection process, and the documents are different.

            Apply online on K-Electric's new connections page at [ke.com.pk](https://www.ke.com.pk/customer-services/new-connections), or on the KE Live app. You can also submit the free paper form at your nearest KE Customer Care Centre.

            For a home, K-Electric asks for an attested copy of the owner's CNIC, attested ownership documents, an existing KE bill, a CNIC copy of one witness, and a new connection affidavit on Rs 200 stamp paper, attested by a Notary Public or Oath Commissioner. Commercial and industrial applicants also need an NTN certificate and Active Taxpayer List status. In Sindh Building Control Authority areas, a completion plan with certificate is needed.

            After you apply, you get a provisional Case ID by SMS from 8119, with login details by SMS and email. Track your case at [new-connections.ke.com.pk](https://new-connections.ke.com.pk). K-Electric then sends an estimate with a detailed cost breakup. You also need an EIK wiring test certificate from the Electrical Inspectorate, submitted at your nearest KE customer experience centre.

            ## Questions about a new electricity connection

            **Can I apply at the office instead of online?**

            Yes. The application form is free at sub-division offices, and MEPCO customers can apply at a customer facilitation centre.

            **Can a tenant apply for a new connection?**

            Yes, with the owner's NOC, the owner's CNIC, and the owner's own affidavit on Rs 50 stamp paper. The connection is in the applicant's name, but it is not proof of ownership of the property.

            **What is the security deposit?**

            The deposit is shown on your demand notice and depends on your load. No fixed figure is given here — the amount quoted in different places could not be verified against an official source.

            **How do I check my bill once the connection is live?**

            You will get a 14-digit reference number on your bill. Use it to [check your bill online](/how-to-check-bill). If you cannot find it, see [how to find an electricity reference number](/guides/how-to-find-an-electricity-reference-number).
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-5),
            UpdatedAt = now.AddMinutes(-5)
        },
        new()
        {
            Title = "Solar Net Metering in Pakistan | WAPDA Bills",
            Heading = "Solar net metering in Pakistan",
            Slug = "solar-net-metering-pakistan",
            Excerpt = "Net metering is now net billing for new solar connections in Pakistan. What changed in 2026, what you are paid for exported units, and how to apply.",
            MetaDescription = "Solar net metering in Pakistan: how net billing works, the application route, and what changes on your bill after solar is installed.",
            MetaKeywords = "solar net metering Pakistan, net billing Pakistan, NEPRA prosumer regulations 2026, solar buyback rate Pakistan, net metering application Pakistan, green meter Pakistan, solar export rate Pakistan",
            Body = """
            Planning rooftop solar in Pakistan? The old net metering deal no longer applies to new connections. Since 9 February 2026, every new solar connection is on **net billing** under NEPRA's Prosumer Regulations 2026, and the units you send to the grid are now worth far less than the units you take from it. The rules changed three times during 2026 — confirm the current export rate with your DISCO first.

            ## What changed in 2026

            Under the old system, which ran from 2015, exported units cancelled out imported units one for one — an exported unit was worth roughly what a grid unit cost.

            On 9 February 2026, NEPRA notified the **NEPRA (Prosumer) Regulations, 2026 (S.R.O. 251(I)/2026)**, repealing the 2015 regulations and replacing them with net billing for new solar, wind and biogas connections.

            Two amendments followed: one dated 2 April 2026 protected existing net metering consumers, who keep their old terms until their agreement ends; one dated 6 August 2026 let DISCOs approve small home systems of 25 kW or below directly, with no NEPRA approval. NEPRA is also reviewing the purchase price for 2027, which would reset the export rate — treat every figure here as dated.

            ## How net billing works on your bill

            Net billing prices your imports and your exports separately, at two different rates.

            - **Units you take from the grid** are billed at your normal tariff, slab by slab, as before — see the [unit rates and tariff page](/unit-rates-tariff) or the [bill calculator](/bill-calculator).
            - **Units you send to the grid** are credited at the National Average Energy Purchase Price, a much lower rate set by NEPRA — **Rs 8.13 per unit for April to June 2026** (S.R.O. 1501(I)/2026); press reports quoted about Rs 10 to Rs 11 at notification. The rate can change, so get the current figure from your DISCO in writing before you buy.
            - **The gap is the whole story.** At that value, 100 exported units earned Rs 813, while 100 grid units cost several thousand rupees — solar saves most when you use the power yourself.

            ## If you already have net metering

            If you held a valid net metering agreement before 9 February 2026, the 2 April 2026 amendment protects you: you stay on the old rate and the old one-for-one method until your agreement expires. NEPRA valued old net metering exports at **Rs 25.32 per unit for April to June 2026**, against Rs 8.13 for new connections. Protection follows the agreement you signed, not the date your panels were installed.

            - **When your agreement ends, any renewal is under net billing.**
            - **Adding panels or a bigger inverter can move you onto net billing** — ask your DISCO in writing before you change anything.

            ## Who can apply, and how big the system can be

            - You need a **three-phase connection** (400 V or 11 kV). Domestic, commercial, industrial, agricultural, general services and bulk-supply consumers can all apply.
            - The system must be **between 1 kW and 1 MW** and **no bigger than your sanctioned load** — with a 5 kW load, apply for a load extension first if you need more.
            - Your DISCO must refuse new applications once generation on your transformer reaches **80% of its rated capacity** — on a street full of solar homes, this can block you.
            - Systems of **250 kW or above** need a load flow study through the DISCO or a Pakistan Engineering Council registered consultant.

            ## How to apply for net billing

            Apply through your DISCO — most applications go through the PITC net billing portal, and your installer will usually handle it for you.

            1. Confirm you have a three-phase connection and enough sanctioned load — if not, apply for a load extension first.
            2. Apply on the [PITC net billing portal](https://nmp.pitc.com.pk) or at your DISCO's customer service centre — the forms are free.
            3. Attach the documents your DISCO asks for — usually your CNIC, a recent paid bill, the panel and inverter details, and a single-line diagram.
            4. The DISCO must acknowledge a complete application within **5 working days** and finish its technical review within **15 working days**.
            5. The agreement and the connection-charge estimate are each issued within **7 working days**. After you pay the estimate, the meter is installed and the system commissioned within **15 working days**.
            6. For **25 kW or below**, your DISCO approves it with no NEPRA fee. Above 25 kW, the DISCO forwards your file to NEPRA for concurrence (within 7 working days) and a one-time fee of **Rs 1,000 per kW** applies.
            7. You pay for the interconnection work and the meter — a nil NEPRA fee does not mean a free connection.

            These are the maximum times allowed, adding up to about 56 working days if every step takes its full time. If a step runs past its limit, follow up with your DISCO, or call helpline **118** (free) or SMS **8118**.

            ## What changes on your bill after solar

            Your bill will show two separate sets of units: the units you imported from the grid and the units you exported to it. They are no longer netted off against each other.

            - **Daytime use is where the saving is.** Power you use yourself saves the full retail tariff; power you export earns only the lower purchase price.
            - **Evening use is still expensive.** Panels stop producing at sunset, and evening units are billed at the normal tariff — at peak rates in peak hours. Check the seasonal windows on our [peak hours guide](/peak-hours-guide) before judging what a system will save you.
            - **Check your first bills carefully.** After the new meter is installed, [check your bill online](/how-to-check-bill) and confirm the import and export units match your system.
            - **Do not trust a payback promise.** No installer can guarantee a payback period — the export rate can be revised during your five-year agreement. Get the price, expected generation and current export rate in writing first.

            ## Frequently asked questions

            **Is net metering finished in Pakistan?**

            For new connections, yes — since 9 February 2026 they are on net billing under the NEPRA (Prosumer) Regulations, 2026. Existing agreement holders keep the old terms until their agreement expires.

            **What is the buyback rate for solar in Pakistan now?**

            Exports are credited at the National Average Energy Purchase Price, not a fixed rate. NEPRA valued them at Rs 8.13 per unit for April to June 2026; press reports quoted about Rs 10 to Rs 11 at notification. Confirm the current figure with your DISCO.

            **Do I need NEPRA's approval for a home solar system?**

            Not for 25 kW or below — since 6 August 2026 your DISCO approves those directly, with no NEPRA fee. Above 25 kW, NEPRA concurrence is needed, plus a one-time fee of Rs 1,000 per kW.

            **Can I install a system bigger than my sanctioned load?**

            No — the system cannot exceed your sanctioned load (maximum 1 MW). Apply for a load extension first if you need a bigger system.

            **How long does approval take?**

            The regulations allow up to 5 working days to acknowledge, 15 for review, 7 each for the agreement and estimate, and 15 to install the meter after payment — about 56 working days in total, plus 7 for NEPRA concurrence above 25 kW.
            """,
            IsPublished = true,
            PublishedAt = now.AddMinutes(-6),
            UpdatedAt = now.AddMinutes(-6)
        },
    ];
}
