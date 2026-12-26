using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using WapdaBill.Data;

namespace WapdaBill.Services;

/// <summary>One retrievable passage from the site's own content.</summary>
public sealed record KnowledgeChunk(string Title, string Url, string Text);

/// <summary>A chunk returned for a question, with its BM25 score.</summary>
public sealed record RetrievedChunk(KnowledgeChunk Chunk, double Score);

/// <summary>
/// Text normalisation shared by the index and the query: lowercase,
/// tokenise (Latin + Urdu script), drop stopwords, expand Roman Urdu and
/// Urdu-script words to their English canonical tokens, and stem English
/// plurals. The same function runs on both sides so a Roman Urdu question
/// matches English guide text and vice versa.
/// </summary>
internal static class KnowledgeText
{
    private static readonly Regex Splitter =
        new(@"[^a-z0-9\u0600-\u06FF\u0750-\u077F\uFB50-\uFDFF\uFE70-\uFEFF]+", RegexOptions.Compiled);

    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        // English
        "a", "an", "the", "is", "are", "was", "were", "be", "been", "what", "why", "how",
        "when", "where", "who", "which", "can", "could", "would", "should", "i", "my", "me",
        "we", "you", "your", "he", "she", "it", "its", "this", "that", "these", "those",
        "do", "does", "did", "please", "tell", "give", "about", "of", "to", "in", "on",
        "for", "with", "from", "and", "or", "not", "no", "if", "then", "than", "as", "at",
        "by", "am", "per", "isn", "don", "ve", "ll", "re",
        // Roman Urdu
        "kya", "kaise", "kahan", "kab", "hai", "hain", "ho", "gaya", "gayi", "mujhe",
        "mera", "meri", "mere", "mujh", "batao", "bataein", "bataen", "chahiye", "karna",
        "karo", "karein", "kar", "se", "ka", "ki", "ko", "ne", "main", "aap", "ye", "wo",
        "yeh", "woh", "aya", "aaya", "aaye", "kyon", "kyun", "kis", "kin", "tha", "thi",
        "the", "hoga", "hogi", "raha", "rahi", "rahe", "ab", "bhi", "aur", "ya", "par",
        "mein", "nahin", "nahi", "zara", "koi", "kuch", "sab", "har",
        // Urdu script
        "کیا", "کیسے", "کہاں", "کب", "ہے", "ہیں", "ہو", "گیا", "گئی", "مجھے", "میرا",
        "میری", "میرے", "بتائیں", "بتاؤ", "چاہیے", "کرنا", "کرو", "کریں", "سے", "کا",
        "کی", "کو", "نے", "میں", "آپ", "یہ", "وہ", "آیا", "آئے", "کیوں", "کس", "تھا",
        "تھی", "تھے", "ہوگا", "ہوگی", "رہا", "رہی", "رہے", "اب", "بھی", "اور", "یا",
        "پر", "نہیں", "ذرا", "کوئی", "کچھ", "سب", "ہر"
    };

    /// <summary>Non-English token → its English canonical token(s).</summary>
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.Ordinal)
    {
        // Roman Urdu
        ["bijli"] = ["electricity"],
        ["zyada"] = ["high"],
        ["mehnga"] = ["high"],
        ["mahenga"] = ["high"],
        ["kam"] = ["low"],
        ["sasta"] = ["low"],
        ["hawala"] = ["reference"],
        ["tareekh"] = ["date"],
        ["akhri"] = ["last"],
        ["wajah"] = ["reason"],
        ["ke"] = ["kelectric"],
        ["karachi"] = ["kelectric"],
        // Urdu script
        ["بل"] = ["bill"],
        ["بجلی"] = ["electricity"],
        ["حوالہ"] = ["reference"],
        ["نمبر"] = ["number"],
        ["واجب"] = ["due"],
        ["الادا"] = ["due"],
        ["تاریخ"] = ["date"],
        ["آخری"] = ["last"],
        ["مہنگا"] = ["high"],
        ["زیادہ"] = ["high"],
        ["یونٹ"] = ["unit"],
        ["میٹر"] = ["meter"],
        ["ریڈنگ"] = ["reading"],
        ["ادائیگی"] = ["payment"],
        ["چیک"] = ["check"],
        ["محفوظ"] = ["protected"],
        ["ٹیرف"] = ["tariff"],
        ["سرچارج"] = ["surcharge"],
        ["ٹیکس"] = ["tax"],
        ["کمپنی"] = ["company"],
        ["شہر"] = ["city"],
        ["صارف"] = ["consumer"]
    };

    /// <summary>Distinct normalised content tokens, in order of appearance.</summary>
    public static IReadOnlyList<string> Analyze(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        foreach (var token in Tokenize(text))
        {
            if (seen.Add(token))
            {
                result.Add(token);
            }
        }

        return result;
    }

    /// <summary>Normalised tokens with repeats (for term frequencies).</summary>
    public static IEnumerable<string> Tokenize(string text)
    {
        var normalized = text.ToLowerInvariant()
            .Replace("k-electric", "kelectric", StringComparison.Ordinal)
            .Replace("k electric", "kelectric", StringComparison.Ordinal);
        foreach (var raw in Splitter.Split(normalized))
        {
            if (raw.Length == 0 || Stopwords.Contains(raw))
            {
                continue;
            }

            if (Aliases.TryGetValue(raw, out var canonical))
            {
                foreach (var token in canonical)
                {
                    yield return token;
                }

                continue;
            }

            yield return Stem(raw);
        }
    }

    private static string Stem(string token)
    {
        // English plurals only; Urdu-script tokens never end in these letters.
        if (token.Length > 4 && token.EndsWith("ies", StringComparison.Ordinal))
        {
            return token[..^3] + "y";
        }

        if (token.Length > 4 && token.EndsWith("es", StringComparison.Ordinal))
        {
            return token[..^2];
        }

        if (token.Length > 3 && token.EndsWith("s", StringComparison.Ordinal))
        {
            return token[..^1];
        }

        return token;
    }
}

/// <summary>
/// Retrieval for the AI assistant: a small in-process BM25 index built
/// from the site's own content — guides, FAQs, DISCO pages, tariffs and
/// tools. No new packages, no paid APIs, no external embedding calls.
/// The index is rebuilt automatically when the underlying content changes
/// (fingerprint over BlogPosts + ContentSettings), so Admin edits flow
/// through without a deploy. Every chunk carries its source page so
/// answers can cite it.
///
/// NOTE: the live DB's homefaq.1.a / homefaq.2.a answers are stale (they
/// still tell visitors to enter a Customer ID the checker no longer takes;
/// Saad's Admin edit is pending). This service reads the same values the
/// site renders, so those two chunks stay stale until he edits them —
/// the assistant will never contradict the site's own FAQ.
/// </summary>
public sealed class AssistantKnowledgeService
{
    private const string IndexCacheKey = "assistant:knowledge:index";
    private static readonly TimeSpan IndexLifetime = TimeSpan.FromMinutes(30);
    private const int MaxChunksPerQuery = 3;
    private const int MaxChunkChars = 900;
    private const double MinScore = 1.0;
    private const double K1 = 1.2;
    private const double B = 0.75;

    private readonly AppDbContext _db;
    private readonly ContentSettingsService _content;
    private readonly IMemoryCache _cache;
    private readonly ILogger<AssistantKnowledgeService> _logger;

    public AssistantKnowledgeService(
        AppDbContext db,
        ContentSettingsService content,
        IMemoryCache cache,
        ILogger<AssistantKnowledgeService> logger)
    {
        _db = db;
        _content = content;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>How many chunks the current index holds (diagnostics).</summary>
    public int ChunkCount => GetIndex().Chunks.Count;

    /// <summary>
    /// Top chunks for a question, best first. Empty when nothing on the
    /// site matches the question — the caller must then say so honestly
    /// instead of inventing an answer.
    /// </summary>
    public IReadOnlyList<RetrievedChunk> Retrieve(string question)
    {
        var index = GetIndex();
        var queryTerms = KnowledgeText.Analyze(question);
        if (queryTerms.Count == 0 || index.Chunks.Count == 0)
        {
            return [];
        }

        // A chunk must match at least two distinct query terms (or the only
        // term, for a one-word question), so a single shared word such as a
        // city name cannot pull an unrelated page into the answer.
        var minMatched = Math.Min(2, queryTerms.Count);
        var scored = new List<(KnowledgeChunk Chunk, double Score, int Matched)>();
        for (var i = 0; i < index.Chunks.Count; i++)
        {
            var tf = index.TermFreqs[i];
            var matched = 0;
            var score = 0.0;
            foreach (var term in queryTerms)
            {
                if (!tf.TryGetValue(term, out var freq))
                {
                    continue;
                }

                matched++;
                var docsWithTerm = index.DocFreq[term];
                var idf = Math.Log(1 + (index.Chunks.Count - docsWithTerm + 0.5) / (docsWithTerm + 0.5));
                var docLength = index.DocLengths[i];
                score += idf * (freq * (K1 + 1))
                    / (freq + K1 * (1 - B + B * docLength / index.AvgDocLength));
            }

            if (matched >= minMatched && score >= MinScore)
            {
                scored.Add((index.Chunks[i], score, matched));
            }
        }

        return scored
            .OrderByDescending(item => item.Score)
            .Take(MaxChunksPerQuery)
            .Select(item => new RetrievedChunk(item.Chunk, item.Score))
            .ToArray();
    }

    private sealed class Index
    {
        public required string Fingerprint { get; init; }

        public required IReadOnlyList<KnowledgeChunk> Chunks { get; init; }

        public required IReadOnlyList<Dictionary<string, int>> TermFreqs { get; init; }

        public required IReadOnlyList<int> DocLengths { get; init; }

        public required Dictionary<string, int> DocFreq { get; init; }

        public required double AvgDocLength { get; init; }
    }

    private Index GetIndex()
    {
        var fingerprint = ComputeFingerprint();
        if (_cache.TryGetValue(IndexCacheKey, out Index? cached)
            && cached is not null
            && string.Equals(cached.Fingerprint, fingerprint, StringComparison.Ordinal))
        {
            return cached;
        }

        var index = BuildIndex(fingerprint);
        _cache.Set(IndexCacheKey, index, new MemoryCacheEntryOptions { SlidingExpiration = IndexLifetime });
        _logger.LogInformation("Assistant knowledge index rebuilt: {Chunks} chunks.", index.Chunks.Count);
        return index;
    }

    private string ComputeFingerprint()
    {
        var posts = _db.BlogPosts.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Max = g.Max(p => p.UpdatedAt) })
            .FirstOrDefault();
        var settings = _db.ContentSettings.AsNoTracking()
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Max = g.Max(s => s.UpdatedAt) })
            .FirstOrDefault();
        return $"{posts?.Count ?? 0}-{posts?.Max.Ticks ?? 0}-{settings?.Count ?? 0}-{settings?.Max.Ticks ?? 0}";
    }

    private Index BuildIndex(string fingerprint)
    {
        var chunks = new List<KnowledgeChunk>();
        chunks.AddRange(GuideChunks());
        chunks.AddRange(FaqChunks());
        chunks.AddRange(DiscoChunks());
        chunks.AddRange(TariffChunks());
        chunks.AddRange(ToolChunks());
        chunks.AddRange(HowToChunks());

        var termFreqs = new List<Dictionary<string, int>>(chunks.Count);
        var docLengths = new List<int>(chunks.Count);
        var docFreq = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var chunk in chunks)
        {
            // Title tokens count double, so a question naming the topic
            // ranks that page's chunks first.
            var tf = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var token in KnowledgeText.Tokenize(chunk.Text))
            {
                tf[token] = tf.GetValueOrDefault(token) + 1;
            }

            foreach (var token in KnowledgeText.Tokenize(chunk.Title))
            {
                tf[token] = tf.GetValueOrDefault(token) + 2;
            }

            var length = 0;
            foreach (var (term, count) in tf)
            {
                length += count;
                docFreq[term] = docFreq.GetValueOrDefault(term) + 1;
            }

            termFreqs.Add(tf);
            docLengths.Add(length);
        }

        return new Index
        {
            Fingerprint = fingerprint,
            Chunks = chunks,
            TermFreqs = termFreqs,
            DocLengths = docLengths,
            DocFreq = docFreq,
            AvgDocLength = docLengths.Count == 0 ? 1 : docLengths.Average()
        };
    }

    private IEnumerable<KnowledgeChunk> GuideChunks()
    {
        var posts = _db.BlogPosts.AsNoTracking()
            .Where(post => post.IsPublished)
            .OrderBy(post => post.Slug)
            .Select(post => new { post.Title, post.Heading, post.Slug, post.Excerpt, post.Body })
            .ToList();
        foreach (var post in posts)
        {
            var url = "/guides/" + post.Slug;
            var title = string.IsNullOrWhiteSpace(post.Heading) ? post.Title : post.Heading;
            if (!string.IsNullOrWhiteSpace(post.Excerpt))
            {
                yield return new KnowledgeChunk(title, url, StripMarkdown(post.Excerpt));
            }

            foreach (var chunk in ChunkSections(title, url, post.Body))
            {
                yield return chunk;
            }
        }
    }

    private IEnumerable<KnowledgeChunk> FaqChunks()
    {
        foreach (var faq in _content.Faqs())
        {
            yield return new KnowledgeChunk(
                StripMarkdown(faq.Question), "/faqs",
                StripMarkdown(faq.Question) + " " + StripMarkdown(faq.Answer));
        }

        foreach (var faq in _content.HomeFaqs())
        {
            yield return new KnowledgeChunk(
                StripMarkdown(faq.Question), "/",
                StripMarkdown(faq.Question) + " " + StripMarkdown(faq.Answer));
        }
    }

    private IEnumerable<KnowledgeChunk> DiscoChunks()
    {
        var landings = SiteNav.DiscoLandings.ToDictionary(
            link => link.CompanyCode ?? link.Href.Trim('/'), StringComparer.OrdinalIgnoreCase);
        foreach (var company in DiscoCatalog.All)
        {
            var url = landings.TryGetValue(company.Code, out var link) ? link.Href : "/";
            var seo = DiscoSeo.Find(company.Code);
            var text = new StringBuilder();
            text.Append(company.FullName).Append(". ");
            text.Append("Coverage: ").Append(company.Coverage).Append(". ");
            text.Append("Headquarters (head office): ").Append(SiteContent.Headquarters(company.Code)).Append(". ");
            if (!string.IsNullOrWhiteSpace(company.ExternalUrl))
            {
                text.Append("Official site: ").Append(company.ExternalUrl).Append(". ");
            }

            if (seo is not null)
            {
                // KE's PitcUrl is its own site, not the PITC portal.
                text.Append(company.UsesPitc
                    ? "Check bills on the official PITC portal: "
                    : "Check bills on the official K-Electric site: ");
                text.Append(seo.PitcUrl).Append(". ");
            }

            text.Append(DiscoSeo.HelplineNote).Append(' ');
            if (!string.IsNullOrWhiteSpace(company.Note))
            {
                text.Append(company.Note);
            }

            yield return new KnowledgeChunk(company.ShortName + " Bill Online", url, text.ToString());

            if (seo is not null)
            {
                foreach (var faq in seo.Faqs)
                {
                    yield return new KnowledgeChunk(
                        faq.Question, url, faq.Question + " " + faq.Answer);
                }
            }
        }

        // AJKED is not in the catalogue, but it is on PITC — its own chunk.
        var ajked = DiscoSeo.Find("ajked");
        if (ajked is not null)
        {
            var text = new StringBuilder();
            text.Append("AJKED — Azad Jammu and Kashmir Electricity Department. ");
            text.Append("AJKED bills are on the official PITC portal at ").Append(ajked.PitcUrl).Append(". ");
            text.Append("The AJKED reference number is 18 digits, not 14. You have 7 days to pay. ");
            text.Append("This website checks AJK bills here with the 18-digit reference number and U/R letter. ");
            yield return new KnowledgeChunk("AJKED Bill Online", "/ajked-bill", text.ToString());
            foreach (var faq in ajked.Faqs)
            {
                yield return new KnowledgeChunk(faq.Question, "/ajked-bill", faq.Question + " " + faq.Answer);
            }
        }
    }

    private IEnumerable<KnowledgeChunk> TariffChunks()
    {
        const string tariffUrl = "/unit-rates-tariff";
        const string source = " Source: NEPRA uniform tariff, S.R.O. 279(I)/2026.";
        foreach (var category in new[] { "Lifeline", "Protected", "Unprotected" })
        {
            var rows = TariffRates.Table.Where(row => row.Category == category).ToList();
            var text = new StringBuilder();
            text.Append(category).Append(" residential tariff (domestic connections under 5 kW). ");
            foreach (var row in rows)
            {
                text.Append(row.Units).Append(" units: Rs ").Append(row.Rate.ToString("0.00", CultureInfo.InvariantCulture))
                    .Append(" per unit");
                if (row.FixedPerKw > 0)
                {
                    text.Append(", fixed charge Rs ").Append(row.FixedPerKw.ToString("0", CultureInfo.InvariantCulture)).Append(" per kW");
                }

                text.Append(". ");
            }

            if (category == "Protected")
            {
                text.Append("Protected means you used 200 units or less in each of the last six months. ");
                text.Append("Use 201 units in any one month and the whole bill is charged at unprotected rates. ");
            }

            if (category == "Lifeline")
            {
                text.Append("Lifeline is for the lowest-use homes, up to 100 units a month, with no fixed charge. ");
            }

            text.Append(source);
            yield return new KnowledgeChunk("Residential tariff — " + category, tariffUrl, text.ToString());
        }

        var peak = new StringBuilder();
        peak.Append("Time-of-use peak hours (4-hour evening window; the other 20 hours are off-peak). ");
        foreach (var window in TariffRates.PeakWindows)
        {
            peak.Append(window.Season).Append(": ex-WAPDA DISCOs ").Append(window.ExWapda)
                .Append(", Karachi ").Append(window.Karachi).Append(". ");
        }

        peak.Append("Time-of-use rates: peak Rs ").Append(TariffRates.TouPeakExWapda.ToString("0.00", CultureInfo.InvariantCulture))
            .Append(" per unit and off-peak Rs ").Append(TariffRates.TouOffPeakExWapda.ToString("0.00", CultureInfo.InvariantCulture))
            .Append(" per unit for ex-WAPDA DISCOs; Karachi peak Rs ").Append(TariffRates.TouPeakKarachi.ToString("0.00", CultureInfo.InvariantCulture))
            .Append(", off-peak Rs ").Append(TariffRates.TouOffPeakKarachi.ToString("0.00", CultureInfo.InvariantCulture))
            .Append(" per unit. Fixed charge Rs ").Append(TariffRates.TouFixedPerKw.ToString("0", CultureInfo.InvariantCulture))
            .Append(" per kW per month for connections 5 kW and above.");
        yield return new KnowledgeChunk("Peak hours and time-of-use rates", "/peak-hours-guide", peak.ToString());

        yield return new KnowledgeChunk(
            "Late payment surcharge",
            "/late-payment-surcharge-calculator",
            "Late payment surcharge: 5% if you pay in full within 3 days after the due date, and 10% from day 4, worked out on the billed amount without taxes and duties. Pay by the due date and you pay nothing extra. The payable-after-due-date amount on your bill is the total, not the surcharge alone.");
    }

    private IEnumerable<KnowledgeChunk> ToolChunks()
    {
        foreach (var link in SiteNav.ToolLinks)
        {
            var text = link.Title + ". " + (link.Description ?? "");
            yield return new KnowledgeChunk(link.Title, link.Href, StripMarkdown(text));
        }
    }

    private IEnumerable<KnowledgeChunk> HowToChunks()
    {
        var findSteps = _content.FindSteps();
        if (findSteps.Count > 0)
        {
            var text = new StringBuilder("Where to find your reference number. ");
            foreach (var step in findSteps)
            {
                text.Append(step.Title).Append(": ").Append(step.Text).Append(' ');
            }

            yield return new KnowledgeChunk(
                "Where to find your reference number", "/how-to-check-bill", text.ToString());
        }

        var howSteps = _content.HowSteps();
        if (howSteps.Count > 0)
        {
            var text = new StringBuilder("How to check your electricity bill online. ");
            foreach (var step in howSteps)
            {
                text.Append(step.Title).Append(": ").Append(step.Text).Append(' ');
            }

            yield return new KnowledgeChunk("How to check your bill online", "/", text.ToString());
        }

        foreach (var charge in _content.Charges())
        {
            yield return new KnowledgeChunk(
                charge.Title, "/guides/how-to-read-your-electricity-bill",
                charge.Title + ". " + charge.Text);
        }
    }

    /// <summary>Split a guide body into chunks by "## " section, then by
    /// paragraph, each at most <see cref="MaxChunkChars"/> characters.</summary>
    private static IEnumerable<KnowledgeChunk> ChunkSections(string title, string url, string body)
    {
        var sections = new List<(string Heading, string Text)>();
        var currentHeading = "";
        var current = new StringBuilder();
        foreach (var rawLine in (body ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                sections.Add((currentHeading, current.ToString()));
                currentHeading = line[3..].Trim();
                current.Clear();
                continue;
            }

            current.AppendLine(line);
        }

        sections.Add((currentHeading, current.ToString()));

        foreach (var (heading, text) in sections)
        {
            var cleanHeading = StripMarkdown(heading);
            var paragraphs = StripMarkdown(text)
                .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var chunk = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(cleanHeading))
            {
                chunk.Append(cleanHeading).Append(". ");
            }

            foreach (var paragraph in paragraphs)
            {
                var para = Regex.Replace(paragraph, @"\s+", " ").Trim();
                if (para.Length == 0)
                {
                    continue;
                }

                if (chunk.Length > 0 && chunk.Length + para.Length + 1 > MaxChunkChars)
                {
                    yield return new KnowledgeChunk(title, url, chunk.ToString().Trim());
                    chunk.Clear();
                    if (!string.IsNullOrWhiteSpace(cleanHeading))
                    {
                        chunk.Append(cleanHeading).Append(". ");
                    }
                }

                if (chunk.Length > 0)
                {
                    chunk.Append(' ');
                }

                chunk.Append(para);
            }

            if (chunk.Length > 0)
            {
                yield return new KnowledgeChunk(title, url, chunk.ToString().Trim());
            }
        }
    }

    private static string StripMarkdown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var s = text.Replace("\r\n", "\n");
        s = Regex.Replace(s, @"\[(.*?)\]\(.*?\)", "$1");
        s = Regex.Replace(s, @"#{1,6}\s*", "");
        s = s.Replace("**", "").Replace("__", "");
        s = Regex.Replace(s, @"(?m)^\s*[-*]\s+", "");
        return s.Trim();
    }
}
