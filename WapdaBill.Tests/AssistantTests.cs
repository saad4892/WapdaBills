using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WapdaBill.Data;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Tests;

/// <summary>
/// Tests for the AI assistant's deterministic turn loop and its RAG layer.
/// These tests never touch the network: Gemini has no key in test config
/// (guided mode), and no test sends a complete disco+number pair, so
/// PitcBillService.GetAsync() is never called. A stub captcha solver
/// stands in for Tesseract. The knowledge base is a small in-memory
/// SQLite database seeded with short passages from the real guides.
/// </summary>
public sealed class AssistantTests
{
    private sealed class StubCaptchaSolver : ICaptchaSolver
    {
        public bool Available => false;
        public Task<string?> SolveAsync(byte[] imageBytes, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    /// <summary>In-memory connections must stay rooted or EF closes them.</summary>
    private static readonly List<SqliteConnection> OpenConnections = [];

    private static AssistantConversationService CreateService() =>
        CreateService(new MemoryCache(new MemoryCacheOptions()));

    private static AssistantConversationService CreateService(MemoryCache cache)
    {
        var config = new ConfigurationBuilder().Build();
        var bills = new PitcBillService(cache, NullLogger<PitcBillService>.Instance, new StubCaptchaSolver(), config);
        var gemini = new GeminiProvider(config, cache, NullLogger<GeminiProvider>.Instance);
        var db = CreateKnowledgeDb();
        var content = new ContentSettingsService(db);
        var knowledge = new AssistantKnowledgeService(db, content, cache, NullLogger<AssistantKnowledgeService>.Instance);
        return new AssistantConversationService(bills, gemini, knowledge, cache, NullLogger<AssistantConversationService>.Instance);
    }

    private static AssistantKnowledgeService CreateKnowledgeService()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var db = CreateKnowledgeDb();
        var content = new ContentSettingsService(db);
        return new AssistantKnowledgeService(db, content, cache, NullLogger<AssistantKnowledgeService>.Instance);
    }

    private static AppDbContext CreateKnowledgeDb()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        OpenConnections.Add(connection);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        var now = DateTime.UtcNow;
        db.BlogPosts.AddRange(
            new BlogPost
            {
                Title = "Protected vs Unprotected Consumers | WAPDA Bills",
                Heading = "Protected vs unprotected consumers",
                Slug = "protected-vs-unprotected-consumers",
                Excerpt = "Protected means 200 units or less in each of the last six months.",
                Body = """
                    A protected consumer pays far less for the same electricity than an unprotected one.
                    Protected means you used 200 units or less in each of the last six months.
                    Use 201 units in any one month and the whole bill is charged at the higher unprotected rate.
                    """,
                IsPublished = true,
                PublishedAt = now,
                UpdatedAt = now
            },
            new BlogPost
            {
                Title = "Overbilling? Correct Your Electricity Bill | WAPDA Bills",
                Heading = "Overbilling? Correct your electricity bill",
                Slug = "overbilling-and-bill-correction",
                Excerpt = "Bill higher than it should be? Check the meter reading first.",
                Body = """
                    If your electricity bill looks too high, do not just pay it and forget it.
                    Most overbilling has one of a few clear causes — a wrong meter reading, an estimated bill, or the wrong tariff slab.
                    A wrong reading inflates the units, and the units decide your slab rate.
                    """,
                IsPublished = true,
                PublishedAt = now,
                UpdatedAt = now
            },
            new BlogPost
            {
                Title = "How to Read Your Electricity Bill in Pakistan | WAPDA Bills",
                Heading = "How to read your electricity bill in Pakistan",
                Slug = "how-to-read-your-electricity-bill",
                Excerpt = "Read your Pakistan electricity bill line by line.",
                Body = """
                    Your electricity bill is five blocks: who you are, how many units you used, what those units cost, the taxes on top, and how much to pay by when.
                    The payment block shows the due date, the amount payable within the due date, and the higher amount payable after it.
                    """,
                IsPublished = true,
                PublishedAt = now,
                UpdatedAt = now
            });
        db.SaveChanges();
        return db;
    }

    private static Task<AssistantChatResponse> SendAsync(AssistantConversationService service, string message, string? conversationId = null) =>
        service.HandleAsync(new AssistantChatRequest { ConversationId = conversationId, Message = message }, "127.0.0.1", CancellationToken.None);

    [Fact]
    public async Task Greeting_ReturnsWelcome_AndQuickChips()
    {
        var service = CreateService();
        var response = await SendAsync(service, "hello");
        Assert.Contains("Meter Dost", response.Reply);
        Assert.Equal(4, response.QuickReplies.Length);
        Assert.Equal("idle", response.MascotState);
        Assert.True(response.GuidedMode);
        Assert.False(string.IsNullOrWhiteSpace(response.ConversationId));
    }

    [Fact]
    public async Task KeMention_ReturnsGuidance_AndNeverLooksUp()
    {
        var service = CreateService();
        var response = await SendAsync(service, "my bill is K-Electric");
        Assert.Contains("ke.com.pk", response.Reply);
        Assert.Contains("99000", response.Reply);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task AjkedMention_ReturnsNotSupported()
    {
        var service = CreateService();
        var response = await SendAsync(service, "AJKED bill check karo");
        Assert.Contains("bill.pitc.com.pk/ajkbill", response.Reply);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task DiscoOnly_AsksForReferenceNumber()
    {
        var service = CreateService();
        var response = await SendAsync(service, "LESCO");
        Assert.Contains("14-digit", response.Reply);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task InvalidReference_ReturnsErrorState_WithTryNormalizeMessage()
    {
        var service = CreateService();
        var response = await SendAsync(service, "LESCO 1234567890123");
        Assert.Equal("error", response.MascotState);
        Assert.Contains("14 digits", response.Reply);
    }

    [Fact]
    public async Task NumberWithoutDisco_AsksForDisco()
    {
        var service = CreateService();
        var response = await SendAsync(service, "04115111184500");
        Assert.Contains("LESCO", response.Reply);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task ReferenceGuideQuestion_ReturnsGuideLink()
    {
        var service = CreateService();
        var response = await SendAsync(service, "where is my reference number?");
        Assert.Contains("/how-to-check-bill", response.Reply);
    }

    [Fact]
    public async Task RomanUrduMessage_DetectedAsRomanUrdu()
    {
        var service = CreateService();
        var response = await SendAsync(service, "mera bill kitna aya hai");
        Assert.Equal("ru", response.Lang);
    }

    [Fact]
    public async Task UrduScriptMessage_DetectedAsUrdu()
    {
        var service = CreateService();
        var response = await SendAsync(service, "میرا بل کتنا آیا ہے؟");
        Assert.Equal("ur", response.Lang);
    }

    [Fact]
    public void BillCardDto_OnlyCarriesTheEightRealFields()
    {
        var result = new BillFetchResult
        {
            Success = true,
            Number = "04115111184500",
            SearchBy = "refno",
            RuUsed = "R",
            Company = DiscoCatalog.Find("lesco"),
            Summary = new BillSummary
            {
                Name = "Test Consumer",
                Reference = "04115111184500",
                ConsumerId = "1234567890",
                BillMonth = "DEC 2026",
                DueDate = "25 DEC 26",
                PayableWithin = "1,784",
                PayableAfter = "1,963",
                Units = "19"
            }
        };
        var card = AssistantBillCardDto.From(result);
        Assert.Equal("1,784", card.PayableWithin);
        Assert.Equal("1,963", card.PayableAfter);
        Assert.Equal("/Bill/Result?company=lesco&number=04115111184500&by=refno&ru=R", card.ResultUrl);
    }

    [Fact]
    public async Task ChatRateLimit_BlocksAfterTwentyTurnsPerMinute()
    {
        var service = CreateService();
        AssistantChatResponse? last = null;
        for (var i = 0; i < 20; i++)
        {
            last = await SendAsync(service, "hello");
        }

        Assert.NotNull(last);
        await Assert.ThrowsAsync<AssistantLimitException>(() => SendAsync(service, "hello"));
    }

    // -- RAG: retrieval ------------------------------------------------------

    [Fact]
    public void Rag_Retrieve_ProtectedConsumer_FindsProtectedGuide()
    {
        var knowledge = CreateKnowledgeService();
        var results = knowledge.Retrieve("protected consumer kya hai?");
        Assert.NotEmpty(results);
        Assert.Contains("protected-vs-unprotected-consumers", results[0].Chunk.Url);
    }

    [Fact]
    public void Rag_Retrieve_KeBill_FindsKeChunk()
    {
        var knowledge = CreateKnowledgeService();
        var results = knowledge.Retrieve("KE bill kaise check karein?");
        Assert.NotEmpty(results);
        Assert.Equal("/kelectric-bill", results[0].Chunk.Url);
        // The ke.com.pk fact is in the retrieved set (KE overview chunk).
        Assert.Contains(results, item => item.Chunk.Text.Contains("ke.com.pk", StringComparison.Ordinal));
    }

    [Fact]
    public void Rag_Retrieve_RomanUrduHighBill_FindsGuide()
    {
        var knowledge = CreateKnowledgeService();
        var results = knowledge.Retrieve("mera bill zyada kyun aya hai?");
        Assert.NotEmpty(results);
        Assert.Contains("/guides/", results[0].Chunk.Url);
    }

    [Fact]
    public void Rag_Retrieve_OffTopic_ReturnsNothing()
    {
        var knowledge = CreateKnowledgeService();
        Assert.Empty(knowledge.Retrieve("cricket ka score kya hai?"));
        Assert.Empty(knowledge.Retrieve("what is the weather in Lahore today?"));
    }

    // -- RAG: guided-mode answers -------------------------------------------

    [Fact]
    public async Task Guided_WhyBillHigh_AnswersFromGuide_WithSource()
    {
        var service = CreateService();
        var response = await SendAsync(service, "mera bill zyada kyun aya hai?");
        Assert.True(response.GuidedMode);
        Assert.Equal("idle", response.MascotState);
        Assert.True(response.Reply.Contains("200", StringComparison.Ordinal)
            || response.Reply.Contains("reading", StringComparison.OrdinalIgnoreCase)
            || response.Reply.Contains("protected", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(response.Sources);
        Assert.Contains(response.Sources, source => source.Url.Contains("/guides/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Guided_ProtectedConsumer_AnswersWithSource()
    {
        var service = CreateService();
        var response = await SendAsync(service, "protected consumer kya hai?");
        Assert.Contains("200 units", response.Reply);
        Assert.Contains(response.Sources, source => source.Url.Contains("protected-vs-unprotected-consumers", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Guided_KeCheck_AnswersWithKeLink()
    {
        var service = CreateService();
        var response = await SendAsync(service, "KE bill kaise check karein?");
        Assert.Contains("ke.com.pk", response.Reply);
        Assert.Contains(response.Sources, source => source.Url == "/kelectric-bill");
    }

    [Fact]
    public async Task Guided_OffTopic_DeclinesHonestly()
    {
        var service = CreateService();
        // "ka"/"kya" make this Roman Urdu, so the honest decline comes
        // back in Roman Urdu.
        var response = await SendAsync(service, "cricket ka score kya hai?");
        Assert.True(response.Reply.Contains("don't have information", StringComparison.Ordinal)
            || response.Reply.Contains("maloomat nahi", StringComparison.Ordinal));
        Assert.Empty(response.Sources);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task WeatherQuestion_DoesNotTriggerDisco()
    {
        // "Lahore" inside an unrelated question must not hijack the turn
        // into a bill lookup — the assistant declines honestly instead.
        var service = CreateService();
        var response = await SendAsync(service, "what is the weather in Lahore today?");
        Assert.Contains("don't have information", response.Reply);
        Assert.Null(response.BillCard);
    }

    [Fact]
    public async Task DownloadMyBill_WithFetchedBill_ReturnsDownloadUrlAndNoLinkMessage()
    {
        // Download returns a DownloadUrl the client downloads from
        // directly, plus a short professional confirmation and
        // View/Download buttons — never a raw field dump (2026-12-23).
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(cache);
        var conversation = new AssistantConversation
        {
            Id = "test-download-1",
            LastSummary = new BillSummary
            {
                Name = "Test Consumer",
                Reference = "04115111184500",
                ConsumerId = "1234567890",
                BillMonth = "Nov-26",
                DueDate = "25 Nov 26",
                PayableWithin = "1784",
                PayableAfter = "1823",
                Units = "19"
            },
            LastProviderCode = "lesco",
            LastResultUrl = "/Bill/Result?company=lesco&number=04115111184500&by=refno&ru=U"
        };
        cache.Set("assistant:conv:test-download-1", conversation, TimeSpan.FromMinutes(30));

        var response = await SendAsync(service, "Download My Bill", "test-download-1");

        Assert.Contains("downloading as a PDF", response.Reply);
        Assert.DoesNotContain("Provider", response.Reply);
        Assert.Null(response.BillCard);
        Assert.Contains(response.Actions, a => a.Kind == "download");
        Assert.Contains(response.Actions, a => a.Kind == "view");
        Assert.NotNull(response.DownloadUrl);
        Assert.StartsWith("/Bill/Download", response.DownloadUrl);
        Assert.Contains("company=lesco", response.DownloadUrl);
        Assert.Contains("number=04115111184500", response.DownloadUrl);
        Assert.DoesNotContain("/Bill/Result", response.Reply);
        Assert.Equal("success", response.MascotState);
    }

    [Fact]
    public async Task DownloadMyBill_WithNoBill_AsksForCompanyFirst()
    {
        var service = CreateService();
        var response = await SendAsync(service, "Download My Bill");
        Assert.Null(response.DownloadUrl);
        Assert.Contains("company", response.Reply, StringComparison.OrdinalIgnoreCase);
    }

    private static (AssistantConversationService Service, string Id) SeedBillConversation()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var service = CreateService(cache);
        var id = "test-bill-" + Guid.NewGuid().ToString("N");
        cache.Set("assistant:conv:" + id, new AssistantConversation
        {
            Id = id,
            LastSummary = new BillSummary
            {
                Name = "Test Consumer",
                Reference = "20152623212601",
                ConsumerId = "3150169430",
                BillMonth = "01-Nov-26",
                DueDate = "14 DEC 26",
                PayableWithin = "2,381",
                PayableAfter = "2,458",
                Units = "98"
            },
            LastProviderCode = "mepco",
            LastResultUrl = "/Bill/Result?company=mepco&number=20152623212601&by=refno&ru=U"
        }, TimeSpan.FromMinutes(30));
        return (service, id);
    }

    [Theory]
    [InlineData("downlaod my bill", "downloading as a PDF")]
    [InlineData("bill download karo", "downloading as a PDF")]
    [InlineData("view full bill", "View full bill")]
    [InlineData("due date kya hai", "14 DEC 26")]
    [InlineData("mera bill kitna aya hai", "2,381")]
    [InlineData("units kitne use hue", "98 units")]
    [InlineData("consumer name kya hai", "Test Consumer")]
    [InlineData("mera reference number kya hai", "20152623212601")]
    [InlineData("consumer id batao", "3150169430")]
    [InlineData("ye kis company ka bill hai", "Multan")]
    [InlineData("bill month kaun sa hai", "01-Nov-26")]
    [InlineData("after due date kitna hoga", "2,458")]
    [InlineData("how to pay my bill", "JazzCash")]
    [InlineData("bill paid hai ya nahi", "cannot confirm")]
    public async Task BillIntent_AnswersOnlyWhatWasAsked_NoDump(string message, string expected)
    {
        var (service, id) = SeedBillConversation();
        var response = await SendAsync(service, message, id);
        Assert.Contains(expected, response.Reply);
        Assert.DoesNotContain("**", response.Reply);
        Assert.DoesNotContain("Here are your", response.Reply);
        Assert.Null(response.BillCard);
        Assert.NotEmpty(response.Actions);
    }

    [Fact]
    public async Task DownloadTypo_WithNoBill_AsksCompanyProfessionally()
    {
        var service = CreateService();
        var response = await SendAsync(service, "downlaod my bill");
        Assert.Null(response.DownloadUrl);
        Assert.Contains("download your bill as a PDF", response.Reply);
        Assert.Contains("company", response.Reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AmountQuestion_WithNoBill_AsksCompany()
    {
        var service = CreateService();
        var response = await SendAsync(service, "mera bill kitna aya hai");
        Assert.Contains("payable amount", response.Reply);
    }
}
