using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using WapdaBill.Models;

namespace WapdaBill.Services;

/// <summary>
/// The assistant turn loop. Deterministic slot handling FIRST (DISCO match,
/// reference extraction + TryNormalize, KE/AJKED branches, quick actions);
/// Gemini is used ONLY for free-text understanding and explanation.
/// Bill lookup goes through PitcBillService.GetAsync() only — this service
/// never calls PITC directly and never trusts a number echoed by Gemini.
/// </summary>
public sealed class AssistantConversationService
{
    private const string ConversationCachePrefix = "assistant:conv:";
    private static readonly TimeSpan ConversationLifetime = TimeSpan.FromMinutes(30);
    private const int MaxMessageLength = 2000;
    private const int ChatTurnsPerMinutePerIp = 20;
    private const int LookupsPerHourPerIp = 10;
    private const int LookupsPerConversation = 5;

    private static readonly string[] RomanUrduMarkers =
    [
        // NOTE: deliberately no "bill", "check", "due", "date", "last" —
        // those are ordinary English words too, and they made every English
        // bill question misdetect as Roman Urdu.
        "mera", "meri", "mere", "mujhe", "mujh", "kitna", "kitni", "kitne",
        "kya", "kahan", "kaise", "kab", "hai", "hain", "nahi", "nahin",
        "batao", "bataein", "bataen", "bijli", "paise",
        "rupay", "rupaye", "aaya", "aya", "chahiye",
        "karna", "madad", "samajh", "zyada", "kam", "mahina",
        // Saad's spellings (2026-12-10): "mery lia kia kia akr sakty ho"
        // detected as English because none of its words were listed.
        "mery", "kia", "lia", "liye", "sakty", "sakte", "sakta", "akr", "kar"
    ];

    /// <summary>Lowercase alias → DISCO code. "ajked" is a sentinel: AJKED
    /// is not in the catalogue, so it gets an honest not-supported reply.</summary>
    private static readonly (string Alias, string Code)[] DiscoAliases =
    [
        ("lesco", "lesco"), ("lahore", "lesco"), ("لیسکو", "lesco"),
        ("gepco", "gepco"), ("gujranwala", "gepco"),
        ("fesco", "fesco"), ("faisalabad", "fesco"),
        ("iesco", "iesco"), ("islamabad", "iesco"), ("rawalpindi", "iesco"),
        ("mepco", "mepco"), ("multan", "mepco"),
        ("hazeco", "hazeco"), ("hazara", "hazeco"), ("abbottabad", "hazeco"),
        ("pesco", "pesco"), ("peshawar", "pesco"),
        ("tesco", "tesco"), ("tribal", "tesco"),
        ("hesco", "hesco"), ("hyderabad", "hesco"),
        ("sepco", "sepco"), ("sukkur", "sepco"),
        ("qesco", "qesco"), ("quetta", "qesco"),
        ("k-electric", "ke"), ("k electric", "ke"), ("karachi", "ke"),
        ("ajked", "ajked"), ("ajk", "ajked"), ("azad kashmir", "ajked"),
        ("muzaffarabad", "ajked"), ("kashmir", "ajked")
    ];

    private readonly PitcBillService _bills;
    private readonly GeminiProvider _gemini;
    private readonly AssistantKnowledgeService _knowledge;
    private readonly IMemoryCache _cache;
    private readonly ILogger<AssistantConversationService> _logger;

    /// <summary>Public origin of the site for this request (from the
    /// controller); empty in tests, so source links stay relative there.</summary>
    private string _siteOrigin = "";

    public AssistantConversationService(
        PitcBillService bills,
        GeminiProvider gemini,
        AssistantKnowledgeService knowledge,
        IMemoryCache cache,
        ILogger<AssistantConversationService> logger)
    {
        _bills = bills;
        _gemini = gemini;
        _knowledge = knowledge;
        _cache = cache;
        _logger = logger;
    }

    public async Task<AssistantChatResponse> HandleAsync(
        AssistantChatRequest request,
        string clientIp,
        CancellationToken cancellationToken)
    {
        var message = (request.Message ?? "").Trim();
        if (message.Length == 0 || message.Length > MaxMessageLength)
        {
            throw new AssistantLimitException("Message must be between 1 and 2000 characters.");
        }

        EnforceChatRateLimit(clientIp);

        var conversation = LoadOrCreate(request.ConversationId);
        _siteOrigin = request.SiteOrigin ?? "";
        var lang = DetectLanguage(message);
        conversation.Lang = lang;
        conversation.TurnCount++;

        var response = await HandleTurnAsync(conversation, message, lang, clientIp, cancellationToken);

        response.ConversationId = conversation.Id;
        response.Lang = lang switch
        {
            AssistantLang.Ur => "ur",
            AssistantLang.Ru => "ru",
            _ => "en"
        };
        // No key configured = the whole turn ran in guided mode. (When a key
        // IS configured, only the guided-fallback branch sets this flag.)
        if (!_gemini.Available)
        {
            response.GuidedMode = true;
        }
        _cache.Set(ConversationCachePrefix + conversation.Id, conversation,
            new MemoryCacheEntryOptions { SlidingExpiration = ConversationLifetime });
        return response;
    }

    private async Task<AssistantChatResponse> HandleTurnAsync(
        AssistantConversation conversation,
        string message,
        AssistantLang lang,
        string clientIp,
        CancellationToken cancellationToken)
    {
        var lower = message.ToLowerInvariant();
        var reply = new AssistantChatResponse();

        // --- 1. Greeting / help (short greeting only — a longer message
        // that also asks something falls through to the intent handling) ---
        if (message.Length <= 30 && IsGreeting(lower))
        {
            reply.Reply = T(lang,
                "Hello! I am Meter Dost, your electricity bill assistant. I can check your bill, tell you the due date, or explain your bill. Which company is your bill from?",
                "Assalam-o-Alaikum! Main Meter Dost hoon, aapka electricity bill assistant. Main aapka bill check kar sakta hoon, due date bata sakta hoon ya bill samjha sakta hoon. Aapka bill kis company ka hai?",
                "Assalam-o-Alaikum! Main Meter Dost hoon, aapka electricity bill assistant. Main aapka bill check kar sakta hoon, due date bata sakta hoon ya bill samjha sakta hoon. Aapka bill kis company ka hai?");
            reply.QuickReplies = QuickChips(lang);
            reply.MascotState = "idle";
            conversation.Pending = "none";
            conversation.PendingIntent = null;
            return reply;
        }

        // --- 1b. "What can you do?" — answered instantly from a fixed reply,
        // never via Gemini: this is the most common general question and the
        // model round-trip made it take 10+ seconds (Saad 2026-12-10). The
        // phrases cover his Roman Urdu spelling ("mery lia kia kia akr sakty
        // ho") as well as English and Urdu script. ---
        if (ContainsAny(lower,
                "what can you do", "what do you do", "what can i ask", "your capabilities",
                "kia kia akr", "kia kia kar", "kya kya kar", "kia kia sakty", "kia kia sakte",
                "kya kya sakty", "kya kya sakte", "akr sakty", "akr sakte",
                "mery lia kia", "mery liye kia", "mere lia kia", "mere liye kya",
                "tum kia kar", "tum kya kar", "tum kia kia", "tum kya kya",
                "aap kia kar", "aap kya kar", "kia kar sakty", "kia kar sakte",
                "kya kar sakty", "kya kar sakte",
                "کیا کیا کر", "کیا کر سکتے", "میرے لیے کیا"))
        {
            reply.Reply = T(lang,
                "I can check your duplicate electricity bill, tell you the due date, explain your bill, and download your bill as a PDF. Just tell me your electricity company and the 14-digit reference number from the top of your bill — or tap a quick action below.",
                "میں آپ کا ڈپلیکیٹ بجلی بل چیک کر سکتا ہوں، due date بتا سکتا ہوں، بل سمجھا سکتا ہوں، اور بل PDF میں ڈاؤن لوڈ کر سکتا ہوں۔ بس مجھے اپنی بجلی کمپنی اور بل کے اوپر سے 14 ہندسوں والا حوالہ نمبر بتائیں — یا نیچے سے کوئی شارٹ کٹ دبائیں۔",
                "Main aapka duplicate bijli bill check kar sakta hoon, due date bata sakta hoon, bill samjha sakta hoon, aur bill PDF mein download kar sakta hoon. Bas mujhe apni bijli company aur bill ke upar se 14 hindsoun wala reference number bata dein — ya neeche se koi shortcut dabayein.");
            reply.QuickReplies = QuickChips(lang);
            reply.MascotState = "idle";
            return reply;
        }

        // --- 1c. Bill intent (download/view/due/amount/units/pay/...):
        // matched deterministically, typos and Roman Urdu included, so a
        // bill question never falls through to the model dump. ---
        var intent = DetectBillIntent(lower);
        if (intent is not null)
        {
            var hasNewSlots = MatchDisco(lower) is not null || ExtractNumber(message, lower) is not null;
            if (conversation.LastSummary is not null && !hasNewSlots)
            {
                return AnswerBillIntent(conversation, lang, intent);
            }
            if (!hasNewSlots)
            {
                if (intent == "pay")
                {
                    // General payment guidance needs no bill.
                    reply.Reply = T(lang,
                        "You can pay using your 14-digit reference number through your bank or mobile wallet app (such as JazzCash or EasyPaisa) bill-payment option, or at a bank branch or company office. If you share your company and reference number, I can also tell you the exact amount and due date.",
                        "آپ اپنے 14 ہندسوں والے حوالہ نمبر سے بینک یا موبائل والیٹ ایپ (جیسے JazzCash یا EasyPaisa) کے بل پیمنٹ آپشن سے، یا بینک برانچ یا کمپنی آفس میں ادا کر سکتے ہیں۔ اگر آپ کمپنی اور حوالہ نمبر بتا دیں تو میں درست رقم اور due date بھی بتا سکتا ہوں۔",
                        "Aap apne 14 hindsoun wale reference number se bank ya mobile wallet app (jaise JazzCash ya EasyPaisa) ke bill-payment option se, ya bank branch ya company office mein ada kar sakte hain. Agar aap company aur reference number bata dein to main durust raqam aur due date bhi bata sakta hoon.");
                    reply.QuickReplies = QuickChips(lang);
                    reply.MascotState = "idle";
                    return reply;
                }
                conversation.PendingIntent = intent;
                conversation.Pending = "disco";
                reply.Reply = AskForBillText(lang, intent);
                reply.MascotState = "idle";
                return reply;
            }
            // Company/number in the same message: remember the intent and
            // let the slot handling below run the lookup, which fulfils it.
            conversation.PendingIntent = intent;
        }

        // --- 2. "Where is my reference number?" guidance ---
        if (conversation.LastSummary is null && ContainsAny(lower, "reference number kahan", "reference kahan", "reference number where",
                "where is my reference", "where is the reference", "reference number kahan hai",
                "hawala number", "reference number nahi", "reference number nahi hai",
                "reference number nahi mil", "find reference", "reference number kidhar"))
        {
            reply.Reply = T(lang,
                "The 14-digit reference number is printed at the top of your electricity bill, just under the company name. If you have a previous bill, look at its top-left corner. Full guide: /how-to-check-bill — or send me the number and I will check your bill.",
                "14 ہندسوں والا حوالہ نمبر آپ کے بجلی کے بل کے اوپر چھپا ہوتا ہے، کمپنی کے نام کے نیچے۔ پچھلے بل پر اوپر بائیں جانب دیکھیں۔ مکمل رہنمائی: /how-to-check-bill — یا مجھے نمبر بھیج دیں، میں آپ کا بل چیک کر دوں گا۔",
                "14 hindsoun wala reference number aap ke bijli ke bill ke upar chhapa hota hai, company ke naam ke neeche. Pichle bill par upar left side dekhein. Mukammal guide: /how-to-check-bill — ya mujhe number bhej dein, main aap ka bill check kar doon ga.");
            reply.QuickReplies = QuickChips(lang);
            reply.MascotState = "idle";
            return reply;
        }

        // --- 3. DISCO mention in this message ---
        var discoCode = MatchDisco(lower);
        if (discoCode is not null && !LooksLikeBillRequest(message, lower) && !IsBareDiscoMention(lower))
        {
            // A company or city name inside an unrelated question ("weather
            // in Lahore today") is not a bill request — let the free-text
            // RAG path answer it, or decline honestly, instead of demanding
            // a reference number for a bill nobody asked about.
            discoCode = null;
        }

        if (discoCode == "ajked")
        {
            reply.Reply = T(lang,
                "AJKED (Azad Jammu & Kashmir) bills are on the PITC portal, but this website does not support AJK's 18-digit reference number yet. You can check your bill directly at bill.pitc.com.pk/ajkbill. I can help with LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO and TESCO.",
                "AJKED (آزاد جموں و کشمیر) کے بل PITC پورٹل پر موجود ہیں، لیکن یہ ویب سائٹ ابھی AJK کے 18 ہندسوں والے حوالہ نمبر کو سپورٹ نہیں کرتی۔ آپ اپنا بل براہ راست bill.pitc.com.pk/ajkbill پر چیک کر سکتے ہیں۔ میں LESCO، MEPCO، IESCO، FESCO، GEPCO، PESCO، HESCO، SEPCO، QESCO، HAZECO اور TESCO میں مدد کر سکتا ہوں۔",
                "AJKED (Azad Jammu & Kashmir) ke bill PITC portal par hain, lekin ye website abhi AJK ke 18 hindsoun wale reference number ko support nahi karti. Aap apna bill direct bill.pitc.com.pk/ajkbill par check kar sakte hain. Main LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO aur TESCO mein madad kar sakta hoon.");
            reply.MascotState = "idle";
            return reply;
        }

        if (discoCode is not null)
        {
            var company = DiscoCatalog.Find(discoCode)!;
            if (!company.UsesPitc)
            {
                // K-Electric: guidance only, never a PITC fetch.
                reply.Reply = T(lang,
                    "K-Electric bills are not on the PITC portal, so I cannot fetch them here. Use your 13-digit K-Electric account number on the official site ke.com.pk/bills-e-payments/ — or KE Live, or SMS 8119. K-Electric helpline: 99000.",
                    "کے الیکٹرک کے بل PITC پورٹل پر نہیں ہیں، اس لیے میں انہیں یہاں سے نہیں نکال سکتا۔ اپنا 13 ہندسوں والا کے الیکٹرک اکاؤنٹ نمبر سرکاری سائٹ ke.com.pk/bills-e-payments/ پر استعمال کریں — یا KE Live، یا SMS 8119۔ کے الیکٹرک ہیلپ لائن: 99000۔",
                    "K-Electric ke bill PITC portal par nahi hain, is liye main unhein yahan se nahi nikaal sakta. Apna 13 hindsoun wala K-Electric account number official site ke.com.pk/bills-e-payments/ par use karein — ya KE Live, ya SMS 8119. K-Electric helpline: 99000.");
                reply.MascotState = "idle";
                return reply;
            }

            conversation.DiscoCode = discoCode;
            // The same message may also carry the reference number.
            var sameMessageNumber = ExtractNumber(message, lower);
            if (sameMessageNumber is not null)
            {
                var sameSearchBy = ContainsAny(lower, "customer id", "consumer id", "customer number", "consumer number", "appno")
                    ? "appno"
                    : "refno";
                if (PitcBillService.TryNormalize(sameMessageNumber.Digits, sameSearchBy, sameMessageNumber.Ru, out var sameNumber, out var sameRu, out var sameError))
                {
                    conversation.Number = sameNumber;
                    conversation.SearchBy = sameSearchBy;
                    conversation.Ru = sameRu;
                    return await RunLookupAsync(conversation, lang, clientIp, cancellationToken);
                }

                // A number-like token was sent with the company but is not a
                // valid reference/customer ID — say so plainly.
                reply.Reply = T(lang,
                    sameError ?? "That number does not look right.",
                    sameError ?? "یہ نمبر درست نہیں لگ رہا۔",
                    sameError ?? "Ye number durust nahi lag raha.");
                reply.MascotState = "error";
                return reply;
            }

            if (conversation.Number is not null)
            {
                return await RunLookupAsync(conversation, lang, clientIp, cancellationToken);
            }

            conversation.Pending = "number";
            reply.Reply = T(lang,
                $"Got it — {company.FullName}. Now send me the 14-digit reference number printed at the top of your bill.",
                $"{company.FullName} — ٹھیک ہے۔ اب مجھے اپنے بل کے اوپر چھپا ہوا 14 ہندسوں والا حوالہ نمبر بھیج دیں۔",
                $"{company.FullName} — theek hai. Ab mujhe apne bill ke upar chhapa hua 14 hindsoun wala reference number bhej dein.");
            reply.MascotState = "idle";
            return reply;
        }

        // --- 4. Reference / customer ID in this message ---
        var extracted = ExtractNumber(message, lower);
        if (extracted is not null)
        {
            var searchBy = ContainsAny(lower, "customer id", "consumer id", "customer number", "consumer number", "appno")
                ? "appno"
                : "refno";
            if (!PitcBillService.TryNormalize(extracted.Digits, searchBy, extracted.Ru, out var number, out var ru, out var error))
            {
                reply.Reply = T(lang,
                    error ?? "That number does not look right.",
                    error ?? "یہ نمبر درست نہیں لگ رہا۔",
                    error ?? "Ye number durust nahi lag raha.");
                reply.MascotState = "error";
                return reply;
            }

            conversation.Number = number;
            conversation.SearchBy = searchBy;
            conversation.Ru = ru;
            if (conversation.DiscoCode is null)
            {
                conversation.Pending = "disco";
                reply.Reply = T(lang,
                    "Number noted. Which electricity company is the bill from? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)",
                    "نمبر نوٹ کر لیا۔ بل کس بجلی کمپنی کا ہے؟ (LESCO، MEPCO، IESCO، FESCO، GEPCO، PESCO، HESCO، SEPCO، QESCO، HAZECO، TESCO)",
                    "Number note kar liya. Bill kis bijli company ka hai? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)");
                reply.MascotState = "idle";
                return reply;
            }

            return await RunLookupAsync(conversation, lang, clientIp, cancellationToken);
        }

        // --- 5. Waiting for a slot: the message did not fill it ---
        if (conversation.Pending == "disco")
        {
            reply.Reply = T(lang,
                "Please tell me the electricity company first — for example LESCO, MEPCO or IESCO.",
                "پہلے مجھے بجلی کی کمپنی بتائیں — مثال کے طور پر LESCO، MEPCO یا IESCO۔",
                "Pehle mujhe bijli ki company batayein — misaal ke taur par LESCO, MEPCO ya IESCO.");
            reply.MascotState = "idle";
            return reply;
        }

        if (conversation.Pending == "number")
        {
            reply.Reply = T(lang,
                "Please send the 14-digit reference number from the top of your bill. If you cannot find it, type \"where is my reference number\".",
                "براہ کرم اپنے بل کے اوپر سے 14 ہندسوں والا حوالہ نمبر بھیجیں۔ اگر نہ ملے تو لکھیں \"where is my reference number\"۔",
                "Barah-e-karam apne bill ke upar se 14 hindsoun wala reference number bhejein. Agar na mile to likhein \"where is my reference number\".");
            reply.MascotState = "idle";
            return reply;
        }

        // --- 6. Quick actions without slots ---
        // "Why is my bill high" is a general question, not a request for
        // this bill — answer it from the site's own guides (RAG) instead
        // of demanding the company and reference number first. This check
        // runs BEFORE the "check my bill" branch below, because "mera bill
        // zyada kyun aya hai" also contains "mera bill".
        if (ContainsAny(lower, "bill kyun zyada", "bill zyada kyun", "why is my bill high",
                "why my bill is high", "bill high", "zyada kyun aya", "bill zyada", "bill itna zyada",
                "bill bahut zyada", "bill boht zyada", "bill zyada aya", "bill zyada aaya"))
        {
            return await AnswerFreeTextAsync(conversation, message, lang, cancellationToken);
        }

        if (ContainsAny(lower, "check my bill", "mera bill", "bill check", "bill dekho", "bill dikhao",
                "bill kitna", "bill kitna aya", "bill kitna hai", "mera bill kitna"))
        {
            if (conversation.LastSummary is not null && conversation.DiscoCode is not null)
            {
                return ExplainLastBill(conversation, lang, "check");
            }

            conversation.Pending = "disco";
            reply.Reply = T(lang,
                "Sure — which electricity company is your bill from? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)",
                "ضرور — آپ کا بل کس بجلی کمپنی کا ہے؟ (LESCO، MEPCO، IESCO، FESCO، GEPCO، PESCO، HESCO، SEPCO، QESCO، HAZECO، TESCO)",
                "Zaroor — aap ka bill kis bijli company ka hai? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)");
            reply.MascotState = "idle";
            return reply;
        }

        if (ContainsAny(lower, "due date", "last date", "akhri tareekh", "akhri date", "due kab", "last date kya"))
        {
            if (conversation.LastSummary is not null)
            {
                return ExplainLastBill(conversation, lang, "due");
            }

            conversation.Pending = "disco";
            reply.Reply = T(lang,
                "To find your due date I need your bill first. Which electricity company is it from?",
                "آپ کی due date معلوم کرنے کے لیے پہلے مجھے آپ کا بل چاہیے۔ بل کس کمپنی کا ہے؟",
                "Aap ki due date maloom karne ke liye pehle mujhe aap ka bill chahiye. Bill kis company ka hai?");
            reply.MascotState = "idle";
            return reply;
        }

        if (ContainsAny(lower, "understand my bill", "samjhao", "samjhaen", "bill samjhao", "explain my bill",
                "bill samajh"))
        {
            // "Why is my bill high" is answered by the RAG branch above;
            // this branch is for explaining the fetched bill itself.
            if (conversation.LastSummary is not null)
            {
                return ExplainLastBill(conversation, lang, "explain");
            }

            conversation.Pending = "disco";
            reply.Reply = T(lang,
                "I can explain your bill once I have it. Which electricity company is your bill from?",
                "میں آپ کا بل سمجھا سکتا ہوں جب وہ میرے پاس ہو۔ بل کس کمپنی کا ہے؟",
                "Main aap ka bill samjha sakta hoon jab wo mere paas ho. Bill kis company ka hai?");
            reply.MascotState = "idle";
            return reply;
        }

        if (ContainsAny(lower, "download my bill", "download bill", "bill download", "bill ki copy", "duplicate bill"))
        {
            if (conversation.LastSummary is not null && conversation.LastResultUrl is not null)
            {
                // No link message: the client downloads the PDF directly
                // from DownloadUrl. Reply stays empty so no bubble appears.
                reply.DownloadUrl = ToDownloadUrl(conversation.LastResultUrl);
                reply.Reply = "";
                reply.MascotState = "success";
                return reply;
            }

            // No bill yet: remember the intent, then collect company +
            // reference as usual — the successful lookup fires the download.
            conversation.DownloadAfterLookup = true;
            conversation.Pending = "disco";
            reply.Reply = T(lang,
                "To open your bill for download, I need the company and reference number first. Which electricity company is your bill from?",
                "بل ڈاؤن لوڈ کے لیے کھولنے کے لیے پہلے مجھے کمپنی اور حوالہ نمبر چاہیے۔ بل کس کمپنی کا ہے؟",
                "Bill download ke liye kholne ke liye pehle mujhe company aur reference number chahiye. Bill kis company ka hai?");
            reply.MascotState = "idle";
            return reply;
        }

        // --- 7. Free text: RAG. Retrieved site content grounds Gemini; when
        // Gemini is unavailable the same chunks answer extractively. The
        // old single canned fallback is gone — every free-text question now
        // gets either a grounded answer or an honest "not covered here".
        return await AnswerFreeTextAsync(conversation, message, lang, cancellationToken);
    }

    /// <summary>
    /// Free-text questions, answered from the site's own content. Retrieval
    /// runs first; Gemini (when a key is configured) answers ONLY from the
    /// retrieved chunks plus real bill facts, citing the source pages.
    /// Guided mode answers extractively from the same chunks. When nothing
    /// relevant is retrieved, the assistant says so honestly.
    /// </summary>
    private async Task<AssistantChatResponse> AnswerFreeTextAsync(
        AssistantConversation conversation,
        string message,
        AssistantLang lang,
        CancellationToken cancellationToken)
    {
        var reply = new AssistantChatResponse();
        var retrieved = _knowledge.Retrieve(message);
        // One entry per source page — several chunks from the same guide
        // must not show the same link three times.
        reply.Sources = retrieved
            .GroupBy(item => item.Chunk.Url, StringComparer.Ordinal)
            .Select(group => group.First())
            .Select(item => new AssistantSourceDto(item.Chunk.Title, AbsoluteUrl(item.Chunk.Url)))
            .ToArray();

        var geminiReply = await TryGeminiAsync(conversation, message, lang, retrieved, cancellationToken);
        if (geminiReply is not null)
        {
            reply.Reply = CleanModelReply(geminiReply.Text);
            reply.ModelUsed = geminiReply.Model;
            reply.MascotState = "idle";
            return reply;
        }

        if (retrieved.Count > 0)
        {
            reply.Reply = BuildExtractiveReply(retrieved, lang);
            reply.MascotState = "idle";
            reply.GuidedMode = true;
            return reply;
        }

        reply.Reply = T(lang,
            "I don't have information about that on this site. I can help with electricity bills — check a bill, find a due date, or explain bill charges such as tariffs, protected consumers, or reference numbers. What would you like to know?",
            "اس بارے میں اس سائٹ پر میرے پاس معلومات نہیں ہیں۔ میں بجلی کے بل میں مدد کر سکتا ہوں — بل چیک کرنا، due date معلوم کرنا، یا بل کے چارجز سمجھانا جیسے ٹیرف، protected صارفین، یا حوالہ نمبر۔ آپ کیا جاننا چاہیں گے؟",
            "Is baare mein is site par mere paas maloomat nahi hain. Main bijli ke bill mein madad kar sakta hoon — bill check karna, due date maloom karna, ya bill ke charges samjhana jaise tariff, protected consumers, ya reference number. Aap kya jaanna chahein ge?");
        reply.QuickReplies = QuickChips(lang);
        reply.MascotState = "idle";
        reply.GuidedMode = true;
        return reply;
    }

    /// <summary>
    /// Guided-mode answer: the most relevant retrieved passage(s), trimmed,
    /// each with its source page link. The wrapper is in the user's
    /// language; the passage itself is quoted as written on the site.
    /// </summary>
    private string BuildExtractiveReply(IReadOnlyList<RetrievedChunk> retrieved, AssistantLang lang)
    {
        var sb = new StringBuilder();
        sb.Append(T(lang,
            "Here is what I found on this site:",
            "اس سائٹ پر مجھے یہ ملا:",
            "Is site par mujhe ye mila:"));
        // Prefer two passages from different pages; fall back to the top
        // two chunks when everything came from one page.
        var picked = retrieved
            .GroupBy(item => item.Chunk.Url, StringComparer.Ordinal)
            .Select(group => group.First())
            .Take(2)
            .ToList();
        if (picked.Count < 2)
        {
            picked = retrieved.Take(2).ToList();
        }

        foreach (var item in picked)
        {
            sb.Append("\n\n").Append(TrimSnippet(item.Chunk.Text));
            sb.Append("\n").Append(T(lang, "Source: ", "ماخذ: ", "Source: "))
                .Append(item.Chunk.Title).Append(" — ").Append(AbsoluteUrl(item.Chunk.Url));
        }

        sb.Append("\n\n").Append(T(lang,
            "Want your own bill? Send me the company and the 14-digit reference number from the top of your bill.",
            "اپنا بل چاہیے؟ مجھے کمپنی اور بل کے اوپر سے 14 ہندسوں والا حوالہ نمبر بھیج دیں۔",
            "Apna bill chahiye? Mujhe company aur bill ke upar se 14 hindsoun wala reference number bhej dein."));
        return sb.ToString();
    }

    private static string TrimSnippet(string text, int maxChars = 600)
    {
        var clean = Regex.Replace(text, @"\s+", " ").Trim();
        if (clean.Length <= maxChars)
        {
            return clean;
        }

        var cut = clean.LastIndexOf(". ", maxChars, StringComparison.Ordinal);
        if (cut < maxChars / 2)
        {
            cut = clean.LastIndexOf(' ', maxChars);
        }

        return cut <= 0 ? clean[..maxChars] + "…" : clean[..(cut + 1)] + "…";
    }

    private string AbsoluteUrl(string relativePath) =>
        string.IsNullOrWhiteSpace(_siteOrigin)
            ? relativePath
            : _siteOrigin.TrimEnd('/') + relativePath;

    private async Task<AssistantChatResponse> RunLookupAsync(
        AssistantConversation conversation,
        AssistantLang lang,
        string clientIp,
        CancellationToken cancellationToken)
    {
        var reply = new AssistantChatResponse();
        var company = DiscoCatalog.Find(conversation.DiscoCode)!;

        if (conversation.LookupCount >= LookupsPerConversation)
        {
            reply.Reply = T(lang,
                "You have checked several bills in this chat. Please start a new conversation to check another bill.",
                "آپ نے اس چیٹ میں کئی بل چیک کر لیے ہیں۔ دوسرا بل چیک کرنے کے لیے نئی گفتگو شروع کریں۔",
                "Aap ne is chat mein kai bill check kar liye hain. Doosra bill check karne ke liye nayi guftagu shuru karein.");
            reply.MascotState = "error";
            return reply;
        }

        EnforceLookupRateLimit(clientIp);
        conversation.LookupCount++;

        // The ONLY lookup path — identical to the homepage checker.
        var result = await _bills.GetAsync(company, conversation.Number!, conversation.SearchBy, conversation.Ru, cancellationToken);
        if (!result.Success)
        {
            // A failed lookup must not leave a stale download intent that
            // fires on a later unrelated lookup.
            conversation.DownloadAfterLookup = false;
            conversation.PendingIntent = null;
            reply.Reply = T(lang,
                result.Error ?? "We could not open that bill. Check the number and try again.",
                result.Error ?? "ہم وہ بل نہیں کھول سکے۔ نمبر چیک کر کے دوبارہ کوشش کریں۔",
                result.Error ?? "Hum wo bill nahi khol sakay. Number check kar ke dobara koshish karein.");
            reply.MascotState = "error";
            conversation.Pending = "none";
            return reply;
        }

        conversation.LastSummary = result.Summary;
        conversation.LastProviderCode = company.Code;
        var card = AssistantBillCardDto.From(result);
        conversation.LastResultUrl = card.ResultUrl;
        conversation.Pending = "none";

        // Answer what the user actually asked for (download, due date,
        // amount, ...) concisely; only a plain check shows the full card.
        var pendingIntent = conversation.PendingIntent;
        conversation.PendingIntent = null;
        if (conversation.DownloadAfterLookup)
        {
            conversation.DownloadAfterLookup = false;
            pendingIntent = "download";
        }
        if (pendingIntent is not null && pendingIntent != "check")
        {
            return AnswerBillIntent(conversation, lang, pendingIntent);
        }

        reply.BillCard = card;
        reply.Actions = BillActions(conversation, lang);
        reply.MascotState = "success";
        reply.Reply = BuildBillFoundText(company, result.Summary, lang);
        reply.QuickReplies = T(lang,
            "Find due date|Understand my bill|Download my bill",
            "Due date معلوم کریں|بل سمجھیں|بل ڈاؤن لوڈ کریں",
            "Due date maloom karein|Bill samjhein|Bill download karein").Split('|');
        return reply;
    }

    /// <summary>Explains the already-fetched bill from stored fields only.
    /// Never invents a field that is empty in the record.</summary>
    private AssistantChatResponse ExplainLastBill(AssistantConversation conversation, AssistantLang lang, string mode)
    {
        var reply = new AssistantChatResponse();
        var summary = conversation.LastSummary!;
        var company = DiscoCatalog.Find(conversation.LastProviderCode!)!;
        reply.MascotState = "idle";
        reply.Actions = BillActions(conversation, lang);

        if (mode == "due")
        {
            reply.Reply = string.IsNullOrWhiteSpace(summary.DueDate)
                ? T(lang,
                    "The due date was not in the official record for this bill. Please check the full bill for the date.",
                    "اس بل کے سرکاری ریکارڈ میں due date موجود نہیں تھی۔ تاریخ کے لیے مکمل بل دیکھیں۔",
                    "Is bill ke official record mein due date maujood nahi thi. Tareekh ke liye mukammal bill dekhein.")
                : T(lang,
                    $"Your {company.ShortName} bill is due on {summary.DueDate}. Pay by that date to avoid the higher after-due-date amount.",
                    $"آپ کا {company.ShortName} بل {summary.DueDate} تک واجب الادا ہے۔ زیادہ رقم سے بچنے کے لیے اس تاریخ تک ادا کریں۔",
                    $"Aap ka {company.ShortName} bill {summary.DueDate} tak wajib-ul-ada hai. Zyada raqam se bachne ke liye is tareekh tak ada karein.");
            return reply;
        }

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(summary.BillMonth))
        {
            parts.Add(T(lang, $"Bill month: {summary.BillMonth}.", $"بل کا مہینہ: {summary.BillMonth}۔", $"Bill ka mahina: {summary.BillMonth}."));
        }

        if (!string.IsNullOrWhiteSpace(summary.Units))
        {
            parts.Add(T(lang, $"You used {summary.Units} units.", $"آپ نے {summary.Units} یونٹ استعمال کیے۔", $"Aap ne {summary.Units} unit istemal kiye."));
        }

        if (!string.IsNullOrWhiteSpace(summary.PayableWithin))
        {
            parts.Add(T(lang, $"Payable within the due date: Rs {summary.PayableWithin}.", $"Due date کے اندر قابل ادائیگی: {summary.PayableWithin} روپے۔", $"Due date ke andar qabil-e-adaigi: Rs {summary.PayableWithin}."));
        }

        if (!string.IsNullOrWhiteSpace(summary.PayableAfter))
        {
            // PayableAfter is the TOTAL payable after the due date — never "surcharge".
            parts.Add(T(lang, $"Payable after the due date: Rs {summary.PayableAfter}.", $"Due date کے بعد قابل ادائیگی: {summary.PayableAfter} روپے۔", $"Due date ke baad qabil-e-adaigi: Rs {summary.PayableAfter}."));
        }

        if (!string.IsNullOrWhiteSpace(summary.DueDate))
        {
            parts.Add(T(lang, $"Due date: {summary.DueDate}.", $"Due date: {summary.DueDate}۔", $"Due date: {summary.DueDate}."));
        }

        reply.Reply = parts.Count == 0
            ? T(lang,
                "The official record for this bill has no detail fields to explain. Please open the full bill.",
                "اس بل کے سرکاری ریکارڈ میں سمجھانے کے لیے کوئی تفصیل نہیں ہے۔ براہ کرم مکمل بل کھولیں۔",
                "Is bill ke official record mein samjhane ke liye koi tafseel nahi hai. Barah-e-karam mukammal bill kholein.")
            : string.Join(" ", parts);
        return reply;
    }

    private string BuildBillFoundText(DiscoCompany company, BillSummary summary, AssistantLang lang)
    {
        var month = string.IsNullOrWhiteSpace(summary.BillMonth) ? "" : T(lang, $" for {summary.BillMonth}", $" برائے {summary.BillMonth}", $" baraye {summary.BillMonth}");
        var name = string.IsNullOrWhiteSpace(summary.Name) ? "" : T(lang, $" Consumer: {summary.Name}.", $" صارف: {summary.Name}۔", $" Consumer: {summary.Name}.");
        var units = string.IsNullOrWhiteSpace(summary.Units) ? "" : T(lang, $" Units used: {summary.Units}.", $" استعمال شدہ یونٹس: {summary.Units}۔", $" Units used: {summary.Units}.");
        var amount = string.IsNullOrWhiteSpace(summary.PayableWithin) ? "" : T(lang, $" Payable within the due date: Rs {summary.PayableWithin}.", $" Due date کے اندر قابل ادائیگی: {summary.PayableWithin} روپے۔", $" Due date ke andar qabil-e-adaigi: Rs {summary.PayableWithin}.");
        var due = string.IsNullOrWhiteSpace(summary.DueDate) ? "" : T(lang, $" Due date: {summary.DueDate}.", $" Due date: {summary.DueDate}۔", $" Due date: {summary.DueDate}.");
        return T(lang,
            $"Found it! Your {company.ShortName} bill{month} is ready.{name}{units}{amount}{due}",
            $"مل گیا! آپ کا {company.ShortName} بل{month} تیار ہے۔{name}{units}{amount}{due}",
            $"Mil gaya! Aap ka {company.ShortName} bill{month} tayyar hai.{name}{units}{amount}{due}");
    }

    private async Task<GeminiResult?> TryGeminiAsync(
        AssistantConversation conversation,
        string message,
        AssistantLang lang,
        IReadOnlyList<RetrievedChunk> retrieved,
        CancellationToken cancellationToken)
    {
        if (!_gemini.Available)
        {
            return null;
        }

        var langName = lang switch
        {
            AssistantLang.Ur => "Urdu (Urdu script)",
            AssistantLang.Ru => "Roman Urdu (Urdu written in Latin letters)",
            _ => "English"
        };
        var system = $"""
            You are Meter Dost, the electricity bill assistant for Apna Bills, a Pakistani
            website that checks duplicate electricity bills for LESCO, MEPCO, IESCO, FESCO,
            GEPCO, PESCO, HAZECO, TESCO, HESCO, SEPCO, QESCO and K-Electric.
            Answer in the user's language: {langName}. Be professional, warm and modern,
            like a helpful customer-care assistant. Answer ONLY what the user asked, in
            1-3 short sentences. NEVER list or dump all bill fields, never start with
            "Here are your bill details", and never use markdown, bold, bullets or headings
            — plain text only. If bill facts are provided, use only the one fact the user
            asked about.
            The retrieved site content below is your ONLY source for general questions:
            answer from it and from the bill facts only. Never invent a bill amount, due
            date, reference number, payment status, surcharge amount, or bill history, and
            never answer from general knowledge when the retrieved content says something
            different. End your answer with the source page link(s) from the retrieved
            content. If the retrieved content does not answer the question, say plainly
            that this site does not cover it.
            If the user asks about their own bill, say you need the electricity company and
            the 14-digit reference number from the top of the bill.
            K-Electric bills are not on the PITC portal — direct users to ke.com.pk.
            AJKED (Azad Kashmir) 18-digit references are not supported on this site.
            """;

        string? billFacts = null;
        if (conversation.LastSummary is not null)
        {
            // Non-personal fields only: never Reference, ConsumerId, or Name.
            var s = conversation.LastSummary;
            var facts = new StringBuilder();
            facts.Append("Provider: ").Append(DiscoCatalog.Find(conversation.LastProviderCode!)?.FullName ?? "").Append('\n');
            if (!string.IsNullOrWhiteSpace(s.BillMonth)) facts.Append("Bill month: ").Append(s.BillMonth).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.DueDate)) facts.Append("Due date: ").Append(s.DueDate).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.PayableWithin)) facts.Append("Payable within due date: Rs ").Append(s.PayableWithin).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.PayableAfter)) facts.Append("Payable after due date (total, not surcharge): Rs ").Append(s.PayableAfter).Append('\n');
            if (!string.IsNullOrWhiteSpace(s.Units)) facts.Append("Units: ").Append(s.Units).Append('\n');
            billFacts = facts.ToString();
        }

        var retrievedContext = BuildRetrievedContext(retrieved);
        var result = await _gemini.GenerateAsync(system, message, billFacts, cancellationToken, retrievedContext);
        if (result is not null)
        {
            conversation.LastModel = result.Model;
        }

        return result;
    }

    /// <summary>Builds the RAG context block for Gemini: the retrieved
    /// passages with their source page links. Null when nothing was
    /// retrieved, so Gemini is never asked to answer from nothing.</summary>
    private string? BuildRetrievedContext(IReadOnlyList<RetrievedChunk> retrieved)
    {
        if (retrieved.Count == 0)
        {
            return null;
        }

        var sb = new StringBuilder();
        sb.Append("[Retrieved from the Apna Bills website — answer only from the passages below and the bill facts.]\n");
        var number = 0;
        foreach (var item in retrieved)
        {
            number++;
            sb.Append('\n').Append(number).Append(". ").Append(item.Chunk.Title)
                .Append(" (").Append(AbsoluteUrl(item.Chunk.Url)).Append(")\n")
                .Append(item.Chunk.Text).Append('\n');
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Intent handling (Saad 2026-12-23): users ask in many ways — typos
    // ("downlaod my bill"), Roman Urdu, Urdu script, short fragments.
    // Every bill question is matched deterministically FIRST and answered
    // with only what was asked, professionally, with View/Download
    // buttons. It must never fall through to the model, which used to
    // dump every field as raw markdown ("Here are your MEPCO bill
    // details: * **Provider:** ...").
    // ------------------------------------------------------------------

    private static string? DetectBillIntent(string lower)
    {
        // General "why/how" questions and KE/AJKED go to their own paths
        // (RAG guides / honest guidance), not the bill-intent flow.
        if (ContainsAny(lower, "kyun", "why", "kaise check", "kese check", "how to check",
                "k-electric", "k electric", "ajked", "azad kashmir", "protected", "tariff", "slab"))
        {
            return null;
        }

        // Download / PDF / print / copy — including common misspellings.
        if (Regex.IsMatch(lower, @"\b(download|downlaod|dowload|dwnload|donload|downlod|downloaad)\b")
            || ContainsAny(lower, "bill pdf", "pdf chahiye", "pdf bhej", "bill print", "print bill",
                "print kar", "bill ki copy", "copy chahiye", "bill bhej", "send my bill", "send bill",
                "save my bill", "save bill", "duplicate bill", "duplicate chahiye",
                "ڈاؤن لوڈ", "ڈاون لوڈ", "پرنٹ", "بل بھیج"))
        {
            return "download";
        }

        if (ContainsAny(lower, "view full", "full bill", "pura bill", "poora bill", "mukammal bill",
                "bill dikhao", "bill dikha", "show my bill", "show bill", "open my bill", "open bill",
                "bill kholo", "bill dekhna", "bill dekho", "مکمل بل", "پورا بل", "بل دکھا"))
        {
            return "view";
        }

        if (ContainsAny(lower, "how to pay", "how can i pay", "pay kaise", "pay kese", "payment kaise",
                "payment kese", "bill pay", "pay my bill", "pay karna", "pay karoon", "pay karun",
                "ada kaise", "ada kese", "jazzcash", "easypaisa", "easy paisa",
                "ادا کیسے", "ادائیگی کیسے", "بل کیسے ادا"))
        {
            return "pay";
        }

        if (ContainsAny(lower, "paid hai", "paid or not", "is it paid", "payment ho gayi", "payment ho gai",
                "bill paid", "paid status", "payment status", "ada ho gaya", "jama ho gaya",
                "ادا ہو گیا", "ادائیگی ہو گئی"))
        {
            return "paid";
        }

        if (ContainsAny(lower, "after due", "late fee", "late payment", "surcharge", "due date ke baad",
                "due date guzar", "last date guzar", "late ho", "دیر سے", "due date کے بعد"))
        {
            return "afterdue";
        }

        if (ContainsAny(lower, "due date", "last date", "akhri tareekh", "aakhri tareekh", "akhri date",
                "due kab", "kab tak pay", "kab tak ada", "deadline", "find due",
                "آخری تاریخ", "due date معلوم", "کب تک"))
        {
            return "due";
        }

        if (ContainsAny(lower, "units", "unit kitne", "unit kitnay", "kitne unit", "kitnay unit",
                "consumption", "istemal kitna", "یونٹ"))
        {
            return "units";
        }

        if (ContainsAny(lower, "consumer id", "customer id", "consumer number", "customer number", "appno",
                "کنزیومر آئی ڈی"))
        {
            return "consumerid";
        }

        if (ContainsAny(lower, "my reference", "reference number kya", "reference kya hai", "mera reference",
                "reference batao", "reference number batao", "حوالہ نمبر کیا", "میرا حوالہ"))
        {
            return "reference";
        }

        if (ContainsAny(lower, "consumer name", "kis ke naam", "kis kay naam", "naam kya", "name on the bill",
                "name on bill", "whose name", "صارف کا نام", "کس کے نام"))
        {
            return "name";
        }

        if (ContainsAny(lower, "which company", "kis company", "company kaun", "company konsi", "provider kaun",
                "کس کمپنی", "کون سی کمپنی"))
        {
            return "company";
        }

        if (ContainsAny(lower, "bill month", "kis mahine", "kis mahinay", "mahina kaun", "which month",
                "بل کا مہینہ", "کس مہینے"))
        {
            return "month";
        }

        if (ContainsAny(lower, "understand my bill", "explain my bill", "bill samjhao", "bill samjha",
                "samjhao", "bill samajh", "بل سمجھ", "بل سمجھائیں"))
        {
            return "explain";
        }

        if (ContainsAny(lower, "kitna aya", "kitna aaya", "kitna hai", "kitnay paisay", "kitne paisay",
                "amount", "payable", "total bill", "bill kitna", "raqam", "paisay kitne", "charges kitne",
                "کتنا آیا", "کتنی رقم", "رقم کتنی"))
        {
            return "amount";
        }

        if (ContainsAny(lower, "check my bill", "mera bill check", "bill check", "mera bill",
                "میرا بل چیک", "بل چیک"))
        {
            return "check";
        }

        return null;
    }

    private AssistantActionDto[] BillActions(AssistantConversation conversation, AssistantLang lang)
    {
        if (string.IsNullOrWhiteSpace(conversation.LastResultUrl))
        {
            return [];
        }

        return
        [
            new AssistantActionDto(
                T(lang, "View full bill", "مکمل بل دیکھیں", "Pura bill dekhein"),
                conversation.LastResultUrl, "view"),
            new AssistantActionDto(
                T(lang, "Download PDF", "PDF ڈاؤن لوڈ کریں", "PDF download karein"),
                ToDownloadUrl(conversation.LastResultUrl), "download")
        ];
    }

    private string[] FollowUpChips(AssistantLang lang) => T(lang,
        "Download my bill|View full bill|How to pay",
        "بل ڈاؤن لوڈ کریں|مکمل بل دیکھیں|ادائیگی کیسے کریں",
        "Bill download karein|Pura bill dekhein|Pay kaise karoon").Split('|');

    /// <summary>Answers exactly what was asked from the fetched bill —
    /// one concise, professional reply plus View/Download buttons.
    /// Never re-dumps the whole card for a single-field question.</summary>
    private AssistantChatResponse AnswerBillIntent(AssistantConversation conversation, AssistantLang lang, string intent)
    {
        var reply = new AssistantChatResponse { MascotState = "success" };
        var summary = conversation.LastSummary!;
        var company = DiscoCatalog.Find(conversation.LastProviderCode!)!;
        var month = string.IsNullOrWhiteSpace(summary.BillMonth) ? "" : summary.BillMonth;
        reply.Actions = BillActions(conversation, lang);
        reply.QuickReplies = FollowUpChips(lang);

        string Missing(string fieldEn, string fieldUr, string fieldRu) => T(lang,
            $"The {fieldEn} is not shown in the official record I received. Please tap View full bill to see the complete bill.",
            $"سرکاری ریکارڈ میں {fieldUr} موجود نہیں ہے۔ مکمل بل دیکھنے کے لیے View full bill دبائیں۔",
            $"Official record mein {fieldRu} maujood nahi hai. Pura bill dekhne ke liye View full bill dabayein.");

        switch (intent)
        {
            case "download":
                reply.DownloadUrl = string.IsNullOrWhiteSpace(conversation.LastResultUrl)
                    ? null
                    : ToDownloadUrl(conversation.LastResultUrl);
                reply.Reply = T(lang,
                    $"Your {company.ShortName} bill{(month.Length > 0 ? $" for {month}" : "")} is downloading as a PDF. If it does not start, tap Download PDF below.",
                    $"آپ کا {company.ShortName} بل{(month.Length > 0 ? $" برائے {month}" : "")} PDF میں ڈاؤن لوڈ ہو رہا ہے۔ اگر شروع نہ ہو تو نیچے Download PDF دبائیں۔",
                    $"Aap ka {company.ShortName} bill{(month.Length > 0 ? $" baraye {month}" : "")} PDF mein download ho raha hai. Agar shuru na ho to neeche Download PDF dabayein.");
                break;

            case "view":
                reply.Reply = T(lang,
                    $"Here is your {company.ShortName} bill{(month.Length > 0 ? $" for {month}" : "")}. Tap View full bill to open the complete bill, or Download PDF to save it.",
                    $"یہ رہا آپ کا {company.ShortName} بل{(month.Length > 0 ? $" برائے {month}" : "")}۔ مکمل بل کھولنے کے لیے View full bill، یا محفوظ کرنے کے لیے Download PDF دبائیں۔",
                    $"Ye raha aap ka {company.ShortName} bill{(month.Length > 0 ? $" baraye {month}" : "")}. Pura bill kholne ke liye View full bill, ya save karne ke liye Download PDF dabayein.");
                break;

            case "due":
                reply.Reply = string.IsNullOrWhiteSpace(summary.DueDate)
                    ? Missing("due date", "due date", "due date")
                    : T(lang,
                        $"Your {company.ShortName} bill is due on {summary.DueDate}. Please pay by that date to avoid the higher after-due-date amount.",
                        $"آپ کا {company.ShortName} بل {summary.DueDate} تک واجب الادا ہے۔ زیادہ رقم سے بچنے کے لیے اس تاریخ تک ادا کر دیں۔",
                        $"Aap ka {company.ShortName} bill {summary.DueDate} tak wajib-ul-ada hai. Zyada raqam se bachne ke liye is tareekh tak ada kar dein.");
                break;

            case "amount":
                reply.Reply = string.IsNullOrWhiteSpace(summary.PayableWithin)
                    ? Missing("payable amount", "قابل ادائیگی رقم", "qabil-e-adaigi raqam")
                    : T(lang,
                        $"Your {company.ShortName} bill{(month.Length > 0 ? $" for {month}" : "")} is Rs {summary.PayableWithin}" +
                        (string.IsNullOrWhiteSpace(summary.DueDate) ? "." : $", payable by {summary.DueDate}.") +
                        (string.IsNullOrWhiteSpace(summary.PayableAfter) ? "" : $" After the due date it will be Rs {summary.PayableAfter}."),
                        $"آپ کا {company.ShortName} بل{(month.Length > 0 ? $" برائے {month}" : "")} {summary.PayableWithin} روپے ہے" +
                        (string.IsNullOrWhiteSpace(summary.DueDate) ? "۔" : $"، {summary.DueDate} تک واجب الادا۔") +
                        (string.IsNullOrWhiteSpace(summary.PayableAfter) ? "" : $" Due date کے بعد {summary.PayableAfter} روپے ہو جائے گا۔"),
                        $"Aap ka {company.ShortName} bill{(month.Length > 0 ? $" baraye {month}" : "")} Rs {summary.PayableWithin} hai" +
                        (string.IsNullOrWhiteSpace(summary.DueDate) ? "." : $", {summary.DueDate} tak wajib-ul-ada.") +
                        (string.IsNullOrWhiteSpace(summary.PayableAfter) ? "" : $" Due date ke baad Rs {summary.PayableAfter} ho jayega."));
                break;

            case "afterdue":
                reply.Reply = string.IsNullOrWhiteSpace(summary.PayableAfter)
                    ? Missing("after-due-date amount", "due date کے بعد کی رقم", "due date ke baad ki raqam")
                    : T(lang,
                        $"If you pay after the due date{(string.IsNullOrWhiteSpace(summary.DueDate) ? "" : $" ({summary.DueDate})")}, the total payable will be Rs {summary.PayableAfter}.",
                        $"اگر آپ due date{(string.IsNullOrWhiteSpace(summary.DueDate) ? "" : $" ({summary.DueDate})")} کے بعد ادا کریں تو کل قابل ادائیگی {summary.PayableAfter} روپے ہوگی۔",
                        $"Agar aap due date{(string.IsNullOrWhiteSpace(summary.DueDate) ? "" : $" ({summary.DueDate})")} ke baad ada karein to kul qabil-e-adaigi Rs {summary.PayableAfter} hogi.");
                break;

            case "units":
                reply.Reply = string.IsNullOrWhiteSpace(summary.Units)
                    ? Missing("units used", "استعمال شدہ یونٹ", "units used")
                    : T(lang,
                        $"You used {summary.Units} units{(month.Length > 0 ? $" in {month}" : "")}.",
                        $"آپ نے{(month.Length > 0 ? $" {month} میں" : "")} {summary.Units} یونٹ استعمال کیے۔",
                        $"Aap ne{(month.Length > 0 ? $" {month} mein" : "")} {summary.Units} units istemal kiye.");
                break;

            case "name":
                reply.Reply = string.IsNullOrWhiteSpace(summary.Name)
                    ? Missing("consumer name", "صارف کا نام", "consumer name")
                    : T(lang,
                        $"This bill is in the name of {summary.Name}.",
                        $"یہ بل {summary.Name} کے نام پر ہے۔",
                        $"Ye bill {summary.Name} ke naam par hai.");
                break;

            case "reference":
                reply.Reply = string.IsNullOrWhiteSpace(summary.Reference)
                    ? Missing("reference number", "حوالہ نمبر", "reference number")
                    : T(lang,
                        $"Your reference number is {summary.Reference}.",
                        $"آپ کا حوالہ نمبر {summary.Reference} ہے۔",
                        $"Aap ka reference number {summary.Reference} hai.");
                break;

            case "consumerid":
                reply.Reply = string.IsNullOrWhiteSpace(summary.ConsumerId)
                    ? Missing("consumer ID", "کنزیومر آئی ڈی", "consumer ID")
                    : T(lang,
                        $"Your consumer ID is {summary.ConsumerId}.",
                        $"آپ کی کنزیومر آئی ڈی {summary.ConsumerId} ہے۔",
                        $"Aap ki consumer ID {summary.ConsumerId} hai.");
                break;

            case "company":
                reply.Reply = T(lang,
                    $"This bill is from {company.FullName} ({company.ShortName}).",
                    $"یہ بل {company.FullName} ({company.ShortName}) کا ہے۔",
                    $"Ye bill {company.FullName} ({company.ShortName}) ka hai.");
                break;

            case "month":
                reply.Reply = month.Length == 0
                    ? Missing("bill month", "بل کا مہینہ", "bill month")
                    : T(lang,
                        $"This is your {month} bill.",
                        $"یہ آپ کا {month} کا بل ہے۔",
                        $"Ye aap ka {month} ka bill hai.");
                break;

            case "pay":
                reply.Reply = T(lang,
                    "You can pay using your reference number through your bank or mobile wallet app (such as JazzCash or EasyPaisa) bill-payment option, or at a bank branch or company office. " +
                    (string.IsNullOrWhiteSpace(summary.PayableWithin)
                        ? "Please keep your payment receipt."
                        : $"Your payable amount is Rs {summary.PayableWithin}" +
                          (string.IsNullOrWhiteSpace(summary.DueDate) ? ". " : $" by {summary.DueDate}. ") +
                          "Please keep your payment receipt."),
                    "آپ اپنے حوالہ نمبر سے بینک یا موبائل والیٹ ایپ (جیسے JazzCash یا EasyPaisa) کے بل پیمنٹ آپشن سے، یا بینک برانچ یا کمپنی آفس میں ادا کر سکتے ہیں۔ " +
                    (string.IsNullOrWhiteSpace(summary.PayableWithin)
                        ? "ادائیگی کی رسید سنبھال کر رکھیں۔"
                        : $"آپ کی قابل ادائیگی رقم {summary.PayableWithin} روپے ہے" +
                          (string.IsNullOrWhiteSpace(summary.DueDate) ? "۔ " : $"، {summary.DueDate} تک۔ ") +
                          "ادائیگی کی رسید سنبھال کر رکھیں۔"),
                    "Aap apne reference number se bank ya mobile wallet app (jaise JazzCash ya EasyPaisa) ke bill-payment option se, ya bank branch ya company office mein ada kar sakte hain. " +
                    (string.IsNullOrWhiteSpace(summary.PayableWithin)
                        ? "Payment ki receipt sambhal kar rakhein."
                        : $"Aap ki qabil-e-adaigi raqam Rs {summary.PayableWithin} hai" +
                          (string.IsNullOrWhiteSpace(summary.DueDate) ? ". " : $", {summary.DueDate} tak. ") +
                          "Payment ki receipt sambhal kar rakhein."));
                break;

            case "paid":
                reply.Reply = T(lang,
                    "The official bill record I receive does not show payment status, so I cannot confirm whether this bill is paid. Please check your bank or wallet receipt, or open the full bill below.",
                    "مجھے ملنے والے سرکاری بل ریکارڈ میں ادائیگی کی صورتحال نہیں ہوتی، اس لیے میں تصدیق نہیں کر سکتا کہ یہ بل ادا ہوا ہے یا نہیں۔ براہ کرم اپنی بینک یا والیٹ رسید دیکھیں، یا نیچے مکمل بل کھولیں۔",
                    "Mujhe milne wale official bill record mein payment status nahi hota, is liye main confirm nahi kar sakta ke ye bill paid hai ya nahi. Barah-e-karam apni bank ya wallet receipt dekhein, ya neeche pura bill kholein.");
                break;

            case "explain":
                var explained = ExplainLastBill(conversation, lang, "explain");
                reply.Reply = explained.Reply;
                break;

            default: // check
                reply.BillCard = BuildCard(conversation);
                reply.Reply = BuildBillFoundText(company, summary, lang);
                break;
        }

        return reply;
    }

    private AssistantBillCardDto BuildCard(AssistantConversation conversation)
    {
        var summary = conversation.LastSummary!;
        var company = DiscoCatalog.Find(conversation.LastProviderCode!)!;
        return new AssistantBillCardDto
        {
            ProviderCode = company.Code,
            ProviderName = company.FullName,
            Name = summary.Name,
            Reference = summary.Reference,
            ConsumerId = summary.ConsumerId,
            BillMonth = summary.BillMonth,
            DueDate = summary.DueDate,
            PayableWithin = summary.PayableWithin,
            PayableAfter = summary.PayableAfter,
            Units = summary.Units,
            RuUsed = conversation.Ru,
            ResultUrl = conversation.LastResultUrl ?? ""
        };
    }

    /// <summary>Professional ask when the intent is known but the bill is
    /// not fetched yet — names what the user asked for, then collects
    /// company + reference. The intent is remembered and fulfilled by
    /// the lookup.</summary>
    private string AskForBillText(AssistantLang lang, string intent)
    {
        var (en, ur, ru) = intent switch
        {
            "download" => ("Of course — I can download your bill as a PDF.",
                "ضرور — میں آپ کا بل PDF میں ڈاؤن لوڈ کر سکتا ہوں۔",
                "Zaroor — main aap ka bill PDF mein download kar sakta hoon."),
            "view" => ("Of course — I can open your full bill for you.",
                "ضرور — میں آپ کا مکمل بل کھول سکتا ہوں۔",
                "Zaroor — main aap ka mukammal bill khol sakta hoon."),
            "due" => ("I can tell you the exact due date from your bill.",
                "میں آپ کے بل سے درست due date بتا سکتا ہوں۔",
                "Main aap ke bill se durust due date bata sakta hoon."),
            "amount" => ("I can tell you the exact payable amount from your bill.",
                "میں آپ کے بل سے درست قابل ادائیگی رقم بتا سکتا ہوں۔",
                "Main aap ke bill se durust qabil-e-adaigi raqam bata sakta hoon."),
            "units" => ("I can tell you the units used on your bill.",
                "میں آپ کے بل پر استعمال شدہ یونٹ بتا سکتا ہوں۔",
                "Main aap ke bill par istemal shuda units bata sakta hoon."),
            "pay" => ("I can guide you on paying this bill.",
                "میں اس بل کی ادائیگی میں رہنمائی کر سکتا ہوں۔",
                "Main is bill ki payment mein rehnumai kar sakta hoon."),
            _ => ("Sure — I can help with your bill.",
                "ضرور — میں آپ کے بل میں مدد کر سکتا ہوں۔",
                "Zaroor — main aap ke bill mein madad kar sakta hoon.")
        };
        return T(lang,
            $"{en} Which electricity company is your bill from? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)",
            $"{ur} آپ کا بل کس بجلی کمپنی کا ہے؟ (LESCO، MEPCO، IESCO، FESCO، GEPCO، PESCO، HESCO، SEPCO، QESCO، HAZECO، TESCO)",
            $"{ru} Aap ka bill kis bijli company ka hai? (LESCO, MEPCO, IESCO, FESCO, GEPCO, PESCO, HESCO, SEPCO, QESCO, HAZECO, TESCO)");
    }

    /// <summary>Strips markdown the model sometimes emits (**bold**,
    /// bullets, headings) so chat bubbles always read as clean,
    /// professional plain text.</summary>
    private static string CleanModelReply(string text)
    {
        var clean = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
        clean = Regex.Replace(clean, @"(?m)^\s*[-*•]\s+", "");
        clean = Regex.Replace(clean, @"(?m)^\s*#{1,6}\s+", "");
        clean = clean.Replace("*", "").Replace("`", "");
        clean = Regex.Replace(clean, @"\n{3,}", "\n\n");
        return clean.Trim();
    }

    private static AssistantLang DetectLanguage(string message)
    {
        // Urdu script (Arabic block) anywhere → Urdu.
        if (message.Any(ch => ch is >= '\u0600' and <= '\u06FF' or >= '\u0750' and <= '\u077F' or >= '\uFB50' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFF'))
        {
            return AssistantLang.Ur;
        }

        var words = Regex.Split(message.ToLowerInvariant(), "[^a-z]+")
            .Where(w => w.Length > 1)
            .ToArray();
        if (words.Any(w => RomanUrduMarkers.Contains(w, StringComparer.Ordinal)))
        {
            return AssistantLang.Ru;
        }

        return AssistantLang.En;
    }

    /// <summary>Does the message look like it is about a bill at all
    /// (a bill word, or a number that could be a reference)? Used to stop a
    /// bare city/company name inside an unrelated question from hijacking
    /// the turn into a bill lookup.</summary>
    private static bool LooksLikeBillRequest(string message, string lower) =>
        ContainsAny(lower, "bill", "check", "reference", "number", "due", "unit", "meter",
            "pay", "amount", "kitna", "bijli", "consumer", "customer", "slab", "tariff", "load",
            "بل", "بجلی", "حوالہ", "نمبر")
        || ExtractNumber(message, lower) is not null;

    /// <summary>The message is just the company/city name (one or two
    /// words), e.g. "LESCO" or "k electric" — that is a bill request.</summary>
    private static bool IsBareDiscoMention(string lower)
    {
        var words = Regex.Split(lower, "[^a-z\u0600-\u06FF]+").Where(w => w.Length > 0).ToArray();
        return words.Length <= 2;
    }

    private static string? MatchDisco(string lower)
    {
        foreach (var (alias, code) in DiscoAliases)
        {
            // Word-boundary match so "ke" does not match inside other words.
            var pattern = alias.Any(char.IsLetter) && alias.All(ch => ch is >= 'a' and <= 'z' or '-' or ' ')
                ? $@"\b{Regex.Escape(alias)}\b"
                : Regex.Escape(alias);
            if (Regex.IsMatch(lower, pattern))
            {
                return code;
            }
        }

        return null;
    }

    private sealed record ExtractedNumber(string Digits, string Ru);

    private static ExtractedNumber? ExtractNumber(string message, string lower)
    {
        // A run of digits (spaces/dashes allowed inside) with an optional
        // trailing U/R letter, e.g. "04115111184500" or "0411 5111 1845 00 R".
        foreach (Match match in Regex.Matches(message, @"\d[\d\s\-]{6,20}\d"))
        {
            var digits = new string(match.Value.Where(char.IsDigit).ToArray());
            if (digits.Length is < 8 or > 14)
            {
                continue;
            }

            var ru = "";
            var after = match.Index + match.Length;
            if (after < message.Length && (message[after] is 'U' or 'u' or 'R' or 'r'))
            {
                ru = char.ToUpperInvariant(message[after]).ToString();
            }
            else if (match.Value.TrimEnd().EndsWith("U", StringComparison.OrdinalIgnoreCase)
                || match.Value.TrimEnd().EndsWith("R", StringComparison.OrdinalIgnoreCase))
            {
                ru = match.Value.TrimEnd()[^1].ToString().ToUpperInvariant();
            }

            return new ExtractedNumber(digits, ru);
        }

        return null;
    }

    private static bool IsGreeting(string lower) =>
        Regex.IsMatch(lower, @"\b(assalam|salam|hello|hi|hey|aoa|adaab|good morning|good evening)\b");

    private static bool ContainsAny(string lower, params string[] needles) =>
        needles.Any(n => lower.Contains(n, StringComparison.Ordinal));

    /// <summary>Derives GET /Bill/Download from the /Bill/Result URL —
    /// same company, number, search-by and U/R, so the PDF is the same bill.</summary>
    private static string ToDownloadUrl(string resultUrl) =>
        resultUrl.Replace("/Bill/Result", "/Bill/Download", StringComparison.Ordinal);

    private static string T(AssistantLang lang, string en, string ur, string ru) => lang switch
    {
        AssistantLang.Ur => ur,
        AssistantLang.Ru => ru,
        _ => en
    };

    private static string[] QuickChips(AssistantLang lang) => T(lang,
        "Check My Bill|Find Due Date|Understand My Bill|Download My Bill",
        "میرا بل چیک کریں|Due Date معلوم کریں|بل سمجھیں|بل ڈاؤن لوڈ کریں",
        "Mera Bill Check Karein|Due Date Maloom Karein|Bill Samjhein|Bill Download Karein").Split('|');

    private AssistantConversation LoadOrCreate(string? conversationId)
    {
        if (!string.IsNullOrWhiteSpace(conversationId)
            && _cache.TryGetValue(ConversationCachePrefix + conversationId, out AssistantConversation? existing)
            && existing is not null)
        {
            return existing;
        }

        return new AssistantConversation();
    }

    private void EnforceChatRateLimit(string clientIp)
    {
        var minute = DateTime.UtcNow.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        var key = $"assistant:ip:{clientIp}:chat:{minute}";
        var count = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2);
            return 0;
        });
        if (count >= ChatTurnsPerMinutePerIp)
        {
            throw new AssistantLimitException("Too many messages. Please wait a minute and try again.");
        }

        _cache.Set(key, count + 1, TimeSpan.FromMinutes(2));
    }

    private void EnforceLookupRateLimit(string clientIp)
    {
        var hour = DateTime.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);
        var key = $"assistant:ip:{clientIp}:lookups:{hour}";
        var count = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2);
            return 0;
        });
        if (count >= LookupsPerHourPerIp)
        {
            throw new AssistantLimitException("Too many bill checks from this address. Please try again later.");
        }

        _cache.Set(key, count + 1, TimeSpan.FromHours(2));
    }
}
