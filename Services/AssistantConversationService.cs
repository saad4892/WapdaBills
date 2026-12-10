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

        // --- 2. "Where is my reference number?" guidance ---
        if (ContainsAny(lower, "reference number kahan", "reference kahan", "reference number where",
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
            reply.Reply = geminiReply.Text;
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

        reply.BillCard = card;
        reply.MascotState = "success";
        reply.Reply = BuildBillFoundText(company, result.Summary, lang);
        if (conversation.DownloadAfterLookup)
        {
            conversation.DownloadAfterLookup = false;
            reply.DownloadUrl = ToDownloadUrl(card.ResultUrl);
        }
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
        var card = new AssistantBillCardDto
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
        reply.BillCard = card;
        reply.MascotState = "idle";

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
            You are Meter Dost, the electricity bill assistant for iWAPDA Bills, a Pakistani
            website that checks duplicate electricity bills for LESCO, MEPCO, IESCO, FESCO,
            GEPCO, PESCO, HAZECO, TESCO, HESCO, SEPCO, QESCO and K-Electric.
            Answer in the user's language: {langName}. Keep answers short and simple.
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
        sb.Append("[Retrieved from the iWAPDA Bills website — answer only from the passages below and the bill facts.]\n");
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
