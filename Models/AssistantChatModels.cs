using WapdaBill.Services;

namespace WapdaBill.Models;

/// <summary>
/// Request/response DTOs for POST /api/assistant/chat.
/// The bill card carries ONLY the eight real backend fields (BillSummary)
/// plus the provider and the existing /Bill/Result URL — never a surcharge
/// amount, payment status, issue date, or history (none of those exist).
/// </summary>
public sealed class AssistantChatRequest
{
    public string? ConversationId { get; set; }

    public string Message { get; set; } = "";

    /// <summary>Optional UI language hint ("en" | "ur"). The server still
    /// detects the reply language from the message itself.</summary>
    public string? Lang { get; set; }

    /// <summary>Public origin of the site (set by the controller from the
    /// request, never by the client) — used to build absolute source links.</summary>
    public string? SiteOrigin { get; set; }
}

/// <summary>One tappable action under a reply (View full bill / Download PDF).</summary>
public sealed record AssistantActionDto(string Label, string Url, string Kind);

/// <summary>One cited source page for a RAG answer.</summary>
public sealed record AssistantSourceDto(string Title, string Url);

public sealed class AssistantBillCardDto
{
    public string ProviderCode { get; set; } = "";

    public string ProviderName { get; set; } = "";

    public string Name { get; set; } = "";

    public string Reference { get; set; } = "";

    public string ConsumerId { get; set; } = "";

    public string BillMonth { get; set; } = "";

    public string DueDate { get; set; } = "";

    public string PayableWithin { get; set; } = "";

    public string PayableAfter { get; set; } = "";

    public string Units { get; set; } = "";

    public string RuUsed { get; set; } = "";

    /// <summary>Existing result page — the only "view full bill" target.</summary>
    public string ResultUrl { get; set; } = "";

    public static AssistantBillCardDto From(BillFetchResult result)
    {
        var company = result.Company;
        return new AssistantBillCardDto
        {
            ProviderCode = company?.Code ?? "",
            ProviderName = company?.FullName ?? company?.ShortName ?? "",
            Name = result.Summary.Name,
            Reference = result.Summary.Reference,
            ConsumerId = result.Summary.ConsumerId,
            BillMonth = result.Summary.BillMonth,
            DueDate = result.Summary.DueDate,
            PayableWithin = result.Summary.PayableWithin,
            PayableAfter = result.Summary.PayableAfter,
            Units = result.Summary.Units,
            RuUsed = result.RuUsed,
            ResultUrl = company is null
                ? ""
                : $"/Bill/Result?company={Uri.EscapeDataString(company.Code)}&number={Uri.EscapeDataString(result.Number)}&by={Uri.EscapeDataString(result.SearchBy)}&ru={Uri.EscapeDataString(result.RuUsed)}"
        };
    }
}

public sealed class AssistantChatResponse
{
    public string ConversationId { get; set; } = "";

    public string Reply { get; set; } = "";

    /// <summary>"en" | "ur" | "ru" (Roman Urdu).</summary>
    public string Lang { get; set; } = "en";

    /// <summary>Mascot state hint: idle | success | error. The client owns
    /// listening/thinking/responding while the user types and waits.</summary>
    public string MascotState { get; set; } = "idle";

    public AssistantBillCardDto? BillCard { get; set; }

    /// <summary>Source pages the reply was grounded in (RAG). Empty for
    /// deterministic bill answers, which carry the bill card instead.</summary>
    public AssistantSourceDto[] Sources { get; set; } = [];

    public string[] QuickReplies { get; set; } = [];

    /// <summary>Tappable View/Download buttons for this reply.</summary>
    public AssistantActionDto[] Actions { get; set; } = [];

    /// <summary>Client download trigger (GET /Bill/Download). The client
    /// starts the download from this URL directly — it is NEVER rendered
    /// as a visible link or quoted in the reply text.</summary>
    public string? DownloadUrl { get; set; }

    /// <summary>True when no Gemini key is configured or every Gemini model
    /// failed — the deterministic guided flow still answered the turn.</summary>
    public bool GuidedMode { get; set; }

    public string? ModelUsed { get; set; }
}

public enum AssistantLang
{
    En,
    Ur,
    Ru
}

/// <summary>
/// Server-side conversation state (IMemoryCache, ~30 min sliding expiry).
/// Stores slots only — never DisplayHtml, never a full bill document.
/// </summary>
public sealed class AssistantConversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public AssistantLang Lang { get; set; } = AssistantLang.En;

    public string? DiscoCode { get; set; }

    public string? Number { get; set; }

    public string SearchBy { get; set; } = "refno";

    public string Ru { get; set; } = "";

    public BillSummary? LastSummary { get; set; }

    public string? LastProviderCode { get; set; }

    public string? LastResultUrl { get; set; }

    public int TurnCount { get; set; }

    public int LookupCount { get; set; }

    public string? LastModel { get; set; }

    /// <summary>What the assistant is waiting for: none | disco | number.</summary>
    public string Pending { get; set; } = "none";

    /// <summary>True when the user tapped "Download my bill" before any
    /// bill was fetched: the next successful lookup in this conversation
    /// also returns its DownloadUrl. Cleared on success and on a failed
    /// lookup, so it never fires on a later unrelated lookup.</summary>
    public bool DownloadAfterLookup { get; set; }

    /// <summary>What the user actually asked for (download, due, amount,
    /// units, view, pay, ...) remembered while company/reference are
    /// collected, so the lookup answers THAT question concisely instead
    /// of dumping every bill field.</summary>
    public string? PendingIntent { get; set; }
}

/// <summary>Thrown when a chat or lookup rate limit is hit; the controller
/// maps it to HTTP 429 with a JSON error.</summary>
public sealed class AssistantLimitException : Exception
{
    public AssistantLimitException(string message)
        : base(message)
    {
    }
}
