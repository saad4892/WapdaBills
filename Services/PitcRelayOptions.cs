namespace WapdaBill.Services;

/// <summary>
/// Optional Pakistan hop for PITC. When <see cref="BaseUrl"/> is set, the live host
/// calls the relay instead of bill.pitc.com.pk (which blocks most foreign IPs).
/// </summary>
public sealed class PitcRelayOptions
{
    public const string SectionName = "PitcRelay";
    public const string HttpClientName = "PitcRelay";

    /// <summary>Relay origin, e.g. https://relay.example.com (no trailing slash).</summary>
    public string? BaseUrl { get; set; }

    /// <summary>Shared secret sent as X-Api-Key.</summary>
    public string? ApiKey { get; set; }

    public bool IsEnabled =>
        !string.IsNullOrWhiteSpace(BaseUrl)
        && !string.IsNullOrWhiteSpace(ApiKey)
        && ApiKey.Trim().Length >= 24
        && Uri.TryCreate(BaseUrl.Trim().TrimEnd('/'), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    public string NormalizedBaseUrl => BaseUrl!.Trim().TrimEnd('/');
}
