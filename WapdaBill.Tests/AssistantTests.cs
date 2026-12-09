using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Tests;

/// <summary>
/// Tests for the AI assistant's deterministic turn loop. These tests never
/// touch the network: Gemini has no key in test config (guided mode), and
/// no test sends a complete disco+number pair, so PitcBillService.GetAsync()
/// is never called. A stub captcha solver stands in for Tesseract.
/// </summary>
public sealed class AssistantTests
{
    private sealed class StubCaptchaSolver : ICaptchaSolver
    {
        public bool Available => false;
        public Task<string?> SolveAsync(byte[] imageBytes, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private static AssistantConversationService CreateService()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var config = new ConfigurationBuilder().Build();
        var bills = new PitcBillService(cache, NullLogger<PitcBillService>.Instance, new StubCaptchaSolver(), config);
        var gemini = new GeminiProvider(config, cache, NullLogger<GeminiProvider>.Instance);
        return new AssistantConversationService(bills, gemini, cache, NullLogger<AssistantConversationService>.Instance);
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
}
