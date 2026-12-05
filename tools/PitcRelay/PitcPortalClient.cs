using System.Net;
using System.Text.RegularExpressions;

namespace PitcRelay;

/// <summary>Direct HTTPS client to PITC bill portal (must run from a Pakistan-reachable IP).</summary>
public static class PitcPortalClient
{
    public const string PortalBaseUrl = "https://bill.pitc.com.pk";
    public const string SnapsUrl = "https://usersnap.pitc.com.pk/api/SnapsForDuplicateBill/ToDuplicate";
    public static readonly TimeSpan PortalTimeout = TimeSpan.FromSeconds(40);
    public static readonly TimeSpan SnapsTimeout = TimeSpan.FromSeconds(30);

    public const string UserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/122.0.0.0 Safari/537.36";

    private static readonly HashSet<string> AllowedSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        "lescobill", "mepcobill", "iescobill", "fescobill", "gepcobill",
        "pescobill", "hazecobill", "tescobill", "hescobill", "sepcobill", "qescobill"
    };

    public static bool IsAllowedSlug(string? slug) =>
        !string.IsNullOrWhiteSpace(slug) && AllowedSlugs.Contains(slug.Trim());

    public static async Task<string> FetchBillHtmlAsync(
        string slug,
        string shortName,
        string number,
        string searchBy,
        string ru,
        bool postbackRadio,
        CancellationToken cancellationToken)
    {
        var pageUrl = $"{PortalBaseUrl}/{slug}";

        using var handler = new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            UseCookies = true,
            AllowAutoRedirect = true,
            AutomaticDecompression = DecompressionMethods.All
        };
        using var client = new HttpClient(handler) { Timeout = PortalTimeout };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");

        using var get = await client.GetAsync(pageUrl, cancellationToken);
        var html = await get.Content.ReadAsStringAsync(cancellationToken);
        if (!get.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"PITC did not return the {shortName} page ({(int)get.StatusCode}).",
                inner: null,
                statusCode: get.StatusCode);
        }

        if (postbackRadio)
        {
            var radioFields = BuildFields(html, number, ru, "appno", includeButton: false);
            radioFields["__EVENTTARGET"] = "rbSearchByList$1";
            html = await PostFormAsync(client, pageUrl, radioFields, shortName, cancellationToken);
        }

        var fields = BuildFields(html, number, ru, searchBy, includeButton: true);
        return await PostFormAsync(client, pageUrl, fields, shortName, cancellationToken);
    }

    public static async Task<(int StatusCode, string Body)> PostSnapsAsync(
        string refNo,
        string billMonth,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = SnapsTimeout };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");

        var payload = System.Text.Json.JsonSerializer.Serialize(new { REF_NO = refNo, BILL_MONTH = billMonth });
        using var content = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(SnapsUrl, content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ((int)response.StatusCode, body);
    }

    private static async Task<string> PostFormAsync(
        HttpClient client,
        string pageUrl,
        Dictionary<string, string> fields,
        string companyShortName,
        CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(pageUrl, content, cancellationToken);
        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"PITC did not accept the {companyShortName} search ({(int)response.StatusCode}).",
                inner: null,
                statusCode: response.StatusCode);
        }

        return html;
    }

    private static Dictionary<string, string> BuildFields(
        string html,
        string number,
        string ru,
        string searchBy,
        bool includeButton)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(html, "<input\\b[^>]*>", RegexOptions.IgnoreCase))
        {
            var tag = match.Value;
            var type = Attr(tag, "type");
            if (type.Equals("submit", StringComparison.OrdinalIgnoreCase)
                || type.Equals("radio", StringComparison.OrdinalIgnoreCase)
                || type.Equals("checkbox", StringComparison.OrdinalIgnoreCase)
                || type.Equals("button", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = Attr(tag, "name");
            if (name.Length == 0)
            {
                continue;
            }

            fields[name] = Attr(tag, "value");
        }

        if (!fields.TryGetValue("__VIEWSTATE", out var viewState) || viewState.Length < 20)
        {
            throw new InvalidOperationException("The company bill form could not be read. Try again in a moment.");
        }

        fields["__EVENTTARGET"] = "";
        fields["__EVENTARGUMENT"] = "";
        fields["__LASTFOCUS"] = "";
        fields["rbSearchByList"] = searchBy;
        fields["searchTextBox"] = number;
        fields["ruCodeTextBox"] = searchBy == "refno" ? ru : "";
        if (includeButton)
        {
            fields["btnSearch"] = "Search";
        }

        return fields;
    }

    private static string Attr(string tag, string name)
    {
        var match = Regex.Match(tag, $@"\b{name}\s*=\s*(""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
        if (!match.Success)
        {
            return "";
        }

        var raw = match.Groups[2].Success && match.Groups[2].Length > 0
            ? match.Groups[2].Value
            : match.Groups[3].Value;
        return WebUtility.HtmlDecode(raw);
    }
}
