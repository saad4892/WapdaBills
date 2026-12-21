using Microsoft.AspNetCore.Mvc;
using WapdaBill.Models;
using WapdaBill.Services;

namespace WapdaBill.Controllers;

/// <summary>
/// AI Electricity Bill Assistant: the /assistant page and the JSON chat API.
/// The page is a public, indexable chat UI. The API is
/// anonymous, body-capped, and rate-limited; bill lookup goes through the
/// conversation service, which only calls PitcBillService.GetAsync().
/// </summary>
public class AssistantController : Controller
{
    private readonly AssistantConversationService _assistant;
    private readonly ILogger<AssistantController> _logger;

    public AssistantController(AssistantConversationService assistant, ILogger<AssistantController> logger)
    {
        _assistant = assistant;
        _logger = logger;
    }

    [HttpGet("/assistant")]
    public IActionResult Index()
    {
        ViewData["Title"] = "AI Electricity Bill Assistant | Apna Bills";
        ViewData["Description"] = "Meet Meter Dost, your smart electricity bill assistant. Check your bill, find the due date, or understand your bill — in English, Urdu, or Roman Urdu.";
        var origin = SiteUrl.Origin(Request);
        var url = SiteUrl.Canonical(Request);
        ViewData["JsonLd"] = JsonLd.WebPage(origin, url, "AI Electricity Bill Assistant",
            (string)ViewData["Description"]!,
            [("Home", origin + "/"), ("AI Electricity Bill Assistant", url)])
            + JsonLd.WebApplication(origin, "Meter Dost AI Bill Assistant", url, (string)ViewData["Description"]!);
        return View();
    }

    [HttpPost("/api/assistant/chat")]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(8192)]
    public async Task<IActionResult> Chat([FromBody] AssistantChatRequest? request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { error = "Send a message to start." });
        }

        // The service builds absolute source links from this; the client
        // must never be able to supply it.
        request.SiteOrigin = SiteUrl.Origin(HttpContext.Request);

        if (request.Message.Length > 2000)
        {
            return BadRequest(new { error = "Message is too long. Keep it under 2000 characters." });
        }

        // The reverse proxy (aaPanel nginx) sets X-Forwarded-For; the
        // ForwardedHeaders middleware in Program.cs makes RemoteIpAddress
        // the real client IP.
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        try
        {
            var response = await _assistant.HandleAsync(request, clientIp, cancellationToken);
            return new JsonResult(response);
        }
        catch (AssistantLimitException ex)
        {
            Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return new JsonResult(new { error = ex.Message });
        }
        catch (Exception ex)
        {
            // The chat client only understands JSON: an HTML error page here
            // used to surface in the chat as "Unexpected token '<'..." (Saad
            // 2026-12-10). Every failure from this endpoint is JSON now.
            _logger.LogError(ex, "Assistant chat failed.");
            Response.StatusCode = StatusCodes.Status500InternalServerError;
            return new JsonResult(new { error = "Something went wrong. Please try again." });
        }
    }
}
