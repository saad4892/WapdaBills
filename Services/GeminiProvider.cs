using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace WapdaBill.Services;

/// <summary>
/// Minimal Gemini provider: raw REST + System.Text.Json, no SDK, no new
/// packages. Tries the configured model list in order and returns the first
/// model that produces a usable reply; anything else (HTTP error, empty
/// response, quota failure) moves to the next model. The API key comes from
/// configuration only (VPS env var Gemini__ApiKey) and is never logged.
/// </summary>
public sealed class GeminiProvider
{
    private const string BaseUrl = "https://generativelanguage.googleapis.com/v1beta/models/";

    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(60)
    };

    private readonly IConfiguration _config;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GeminiProvider> _logger;

    public GeminiProvider(IConfiguration config, IMemoryCache cache, ILogger<GeminiProvider> logger)
    {
        _config = config;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>False when no key is configured — the assistant then runs in
    /// guided (deterministic) mode and bill lookup still works.</summary>
    public bool Available => !string.IsNullOrWhiteSpace(_config["Gemini:ApiKey"]);

    /// <summary>
    /// The fallback chain, in order. Defaults are Saad's required order
    /// (2026-12-09): 3.8 Flash → 3.6 Flash → 3.5 Flash. All three IDs were
    /// confirmed LIVE on 2026-12-09 by a models.list call (all present with
    /// generateContent support) and a successful generateContent call on
    /// gemini-3.5-flash — so the chain is wired exactly as specified.
    /// (Note: the public models page at ai.google.dev does not list
    /// gemini-3.5-flash, but the live API check above supersedes that.)
    /// The list is configurable via Gemini:Models if Google changes it.
    /// </summary>
    public IReadOnlyList<string> Models
    {
        get
        {
            var configured = _config.GetSection("Gemini:Models").Get<string[]>();
            if (configured is { Length: > 0 })
            {
                return configured.Where(m => !string.IsNullOrWhiteSpace(m)).ToArray();
            }

            return ["gemini-3.8-flash", "gemini-3.6-flash", "gemini-3.5-flash"];
        }
    }

    public int DailyCap => _config.GetValue("Gemini:DailyCap", 100);

    public int TimeoutSeconds => _config.GetValue("Gemini:TimeoutSeconds", 25);

    /// <summary>
    /// One Gemini call with the full fallback chain. Returns the model id
    /// that answered plus its text, or null when every model failed, the
    /// daily cap is hit, or no key is configured. Never throws for a model
    /// failure — the caller degrades to the guided flow.
    /// <paramref name="billFacts"/> may only contain non-personal bill
    /// fields (provider, month, due date, amounts, units) — never a
    /// reference number, consumer ID, name, or bill HTML.
    /// <paramref name="retrievedContext"/> is the RAG context block built
    /// from the site's own pages; the model must answer only from it.
    /// </summary>
    public async Task<GeminiResult?> GenerateAsync(
        string systemPrompt,
        string userMessage,
        string? billFacts,
        CancellationToken cancellationToken,
        string? retrievedContext = null)
    {
        if (!Available)
        {
            return null;
        }

        if (!TryReserveDailyCall())
        {
            _logger.LogWarning("Gemini daily cap ({Cap}) reached; answering in guided mode.", DailyCap);
            return null;
        }

        var userText = userMessage;
        if (!string.IsNullOrWhiteSpace(retrievedContext))
        {
            userText += "\n\n" + retrievedContext;
        }

        if (!string.IsNullOrWhiteSpace(billFacts))
        {
            userText += "\n\n[Bill facts from the official record — use only these, never invent others]\n" + billFacts;
        }

        foreach (var model in Models)
        {
            var text = await TryModelAsync(model, systemPrompt, userText, cancellationToken);
            if (!string.IsNullOrWhiteSpace(text))
            {
                return new GeminiResult(model, text.Trim());
            }

            _logger.LogWarning("Gemini model {Model} returned no usable result; trying next model.", model);
        }

        return null;
    }

    private bool TryReserveDailyCall()
    {
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var key = "gemini:daily:" + today;
        var count = _cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpiration = DateTime.UtcNow.Date.AddDays(1);
            return 0;
        });
        if (count >= DailyCap)
        {
            return false;
        }

        _cache.Set(key, count + 1, DateTime.UtcNow.Date.AddDays(1));
        return true;
    }

    private async Task<string?> TryModelAsync(
        string model,
        string systemPrompt,
        string userText,
        CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));

            var payload = JsonSerializer.Serialize(new
            {
                system_instruction = new { parts = new[] { new { text = systemPrompt } } },
                contents = new[]
                {
                    new { role = "user", parts = new[] { new { text = userText } } }
                },
                generationConfig = new
                {
                    temperature = 0.7,
                    maxOutputTokens = 600
                }
            });

            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                BaseUrl + Uri.EscapeDataString(model) + ":generateContent")
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            // Key as a header (not in the URL) so it never lands in a log.
            request.Headers.Add("x-goog-api-key", _config["Gemini:ApiKey"]);

            using var response = await Client.SendAsync(request, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Gemini model {Model} failed with HTTP {Status}.", model, (int)response.StatusCode);
                return null;
            }

            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (!root.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0)
            {
                return null;
            }

            var first = candidates[0];
            if (!first.TryGetProperty("content", out var content)
                || !content.TryGetProperty("parts", out var parts)
                || parts.GetArrayLength() == 0)
            {
                return null;
            }

            var sb = new StringBuilder();
            foreach (var part in parts.EnumerateArray())
            {
                if (part.TryGetProperty("text", out var textNode))
                {
                    sb.Append(textNode.GetString());
                }
            }

            var text = sb.ToString().Trim();
            return text.Length == 0 ? null : text;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Gemini model {Model} timed out after {Seconds}s.", model, TimeoutSeconds);
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Gemini model {Model} request failed.", model);
            return null;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Gemini model {Model} returned unparseable JSON.", model);
            return null;
        }
    }
}

public sealed record GeminiResult(string Model, string Text);
