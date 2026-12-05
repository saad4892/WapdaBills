using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using PitcRelay;

var builder = WebApplication.CreateBuilder(args);

var apiKey = builder.Configuration["Relay:ApiKey"]?.Trim() ?? "";
if (apiKey.Length < 24)
{
    throw new InvalidOperationException(
        "Set Relay:ApiKey (min 24 chars) via env Relay__ApiKey or appsettings. " +
        "Generate: openssl rand -hex 32");
}

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 8_192);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var app = builder.Build();
var logger = app.Logger;

app.MapGet("/health", () => Results.Json(new
{
    ok = true,
    service = "PitcRelay",
    utc = DateTime.UtcNow
}));

app.MapGet("/health/pitc", async (CancellationToken ct) =>
{
    var sw = Stopwatch.StartNew();
    try
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", PitcPortalClient.UserAgent);
        using var resp = await client.GetAsync($"{PitcPortalClient.PortalBaseUrl}/mepcobill", ct);
        var preview = (await resp.Content.ReadAsStringAsync(ct));
        if (preview.Length > 120)
        {
            preview = preview[..120];
        }

        return Results.Json(new
        {
            reachedHost = true,
            statusCode = (int)resp.StatusCode,
            elapsedMs = sw.ElapsedMilliseconds,
            bodyPreview = preview
        });
    }
    catch (Exception ex)
    {
        return Results.Json(new
        {
            reachedHost = false,
            statusCode = (int?)null,
            elapsedMs = sw.ElapsedMilliseconds,
            error = ex.GetType().Name,
            message = ex.Message
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapPost("/v1/bill", async (HttpRequest request, CancellationToken ct) =>
{
    if (!IsAuthorized(request, apiKey))
    {
        return Results.Unauthorized();
    }

    BillRequest? body;
    try
    {
        body = await request.ReadFromJsonAsync<BillRequest>(cancellationToken: ct);
    }
    catch
    {
        return Results.BadRequest(new { error = "Invalid JSON body." });
    }

    if (body is null
        || !PitcPortalClient.IsAllowedSlug(body.Slug)
        || string.IsNullOrWhiteSpace(body.Number)
        || body.Number.Length is < 8 or > 14
        || (body.SearchBy is not ("refno" or "appno")))
    {
        return Results.BadRequest(new { error = "Invalid slug, number, or searchBy." });
    }

    var searchBy = body.SearchBy;
    var ru = string.Equals(body.Ru, "R", StringComparison.OrdinalIgnoreCase) ? "R" : "";
    var shortName = string.IsNullOrWhiteSpace(body.ShortName) ? body.Slug! : body.ShortName.Trim();
    var sw = Stopwatch.StartNew();

    try
    {
        var html = await PitcPortalClient.FetchBillHtmlAsync(
            body.Slug!.Trim(),
            shortName,
            body.Number.Trim(),
            searchBy,
            ru,
            body.PostbackRadio,
            ct);

        logger.LogInformation(
            "Relay bill ok. Slug={Slug} SearchBy={SearchBy} NumberLen={NumberLen} ElapsedMs={ElapsedMs} HtmlLen={HtmlLen}",
            body.Slug, searchBy, body.Number.Length, sw.ElapsedMilliseconds, html.Length);

        return Results.Json(new BillResponse(true, html, null));
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
        return Results.StatusCode(499);
    }
    catch (OperationCanceledException ex)
    {
        logger.LogWarning(ex, "Relay bill timeout. Slug={Slug} ElapsedMs={ElapsedMs}", body.Slug, sw.ElapsedMilliseconds);
        return Results.Json(new BillResponse(false, null, "PITC timed out."), statusCode: StatusCodes.Status504GatewayTimeout);
    }
    catch (HttpRequestException ex)
    {
        logger.LogWarning(ex, "Relay bill unreachable. Slug={Slug} ElapsedMs={ElapsedMs}", body.Slug, sw.ElapsedMilliseconds);
        return Results.Json(
            new BillResponse(false, null, "PITC unreachable from relay host."),
            statusCode: StatusCodes.Status502BadGateway);
    }
    catch (InvalidOperationException ex)
    {
        return Results.Json(new BillResponse(false, null, ex.Message), statusCode: StatusCodes.Status502BadGateway);
    }
});

app.MapPost("/v1/snaps", async (HttpRequest request, CancellationToken ct) =>
{
    if (!IsAuthorized(request, apiKey))
    {
        return Results.Unauthorized();
    }

    SnapsRequest? body;
    try
    {
        body = await request.ReadFromJsonAsync<SnapsRequest>(cancellationToken: ct);
    }
    catch
    {
        return Results.BadRequest();
    }

    var refNo = body?.RefNo?.Trim() ?? "";
    var billMonth = body?.BillMonth?.Trim() ?? "";
    if (refNo.Length is < 10 or > 16 || billMonth.Length is < 6 or > 20)
    {
        return Results.BadRequest();
    }

    var sw = Stopwatch.StartNew();
    try
    {
        var (status, responseBody) = await PitcPortalClient.PostSnapsAsync(refNo, billMonth, ct);
        logger.LogInformation(
            "Relay snaps. Status={Status} ElapsedMs={ElapsedMs} RefLen={RefLen}",
            status, sw.ElapsedMilliseconds, refNo.Length);
        return Results.Content(responseBody, "application/json", statusCode: status);
    }
    catch (OperationCanceledException) when (ct.IsCancellationRequested)
    {
        return Results.StatusCode(499);
    }
    catch (OperationCanceledException)
    {
        return Results.Content(
            """{"STATUS":0,"MESSAGE":"The duplicate-bill service timed out."}""",
            "application/json",
            statusCode: StatusCodes.Status504GatewayTimeout);
    }
    catch (HttpRequestException)
    {
        return Results.Content(
            """{"STATUS":0,"MESSAGE":"The duplicate-bill service is unreachable."}""",
            "application/json",
            statusCode: StatusCodes.Status502BadGateway);
    }
});

logger.LogInformation("PitcRelay listening. Health=/health PITC probe=/health/pitc");
app.Run();

static bool IsAuthorized(HttpRequest request, string expectedKey)
{
    if (!request.Headers.TryGetValue("X-Api-Key", out var provided) || provided.Count == 0)
    {
        return false;
    }

    var got = provided.ToString();
    var a = Encoding.UTF8.GetBytes(got);
    var b = Encoding.UTF8.GetBytes(expectedKey);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
}

internal sealed record BillRequest(
    string? Slug,
    string? ShortName,
    string? Number,
    string SearchBy = "refno",
    string? Ru = null,
    bool PostbackRadio = false);

internal sealed record BillResponse(bool Success, string? Html, string? Error);

internal sealed record SnapsRequest(string? RefNo, string? BillMonth);
