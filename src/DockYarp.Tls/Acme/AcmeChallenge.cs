namespace DockYarp.Tls.Acme;

using System.Text.Json.Serialization;

/// <summary>A challenge resource (RFC 8555 §7.1.5, §8).</summary>
/// <remarks>Only <c>type</c> and <c>url</c> are required: RFC 8555 §8 mandates them on every challenge object,
/// while <c>token</c> belongs to the token-based types. A CA may offer types DockYarp does not know (e.g. the
/// token-less <c>dns-persist-01</c>); requiring <c>token</c> made one such entry reject the whole
/// authorization.</remarks>
internal sealed record AcmeChallenge
{
    /// <summary>The challenge type as offered by the CA, e.g. <c>"http-01"</c> or <c>"dns-01"</c>.</summary>
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    /// <summary>URL to POST an empty object to, triggering CA-side validation.</summary>
    [JsonPropertyName("url")]
    public required string Url { get; init; }

    /// <summary>The challenge token, present on token-based types (<c>http-01</c>, <c>dns-01</c>) only.</summary>
    [JsonPropertyName("token")]
    public string? Token { get; init; }
}
