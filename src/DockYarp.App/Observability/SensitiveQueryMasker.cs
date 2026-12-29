namespace DockYarp.App.Observability;

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

/// <summary>Replaces the values of credential-like query parameters before they are logged.</summary>
/// <remarks>
/// A name matches in full, ignoring case, after percent-decoding. Everything that is not masked keeps its exact text.
/// </remarks>
public sealed class SensitiveQueryMasker
{
    /// <summary>The text written in place of a masked value.</summary>
    public const string Mask = "***";

    /// <summary>The parameter names that are always masked.</summary>
    /// <remarks>
    /// Kept out of <see cref="AccessLogOptions"/> so that configured names always add to them. Generic names such as
    /// <c>key</c> or <c>code</c> are left out: they are often harmless and useful in a log.
    /// </remarks>
    public static readonly ImmutableArray<string> BuiltInNames =
    [
        "apikey", "api_key", "api-key", "x-api-key",
        "token", "access_token", "refresh_token", "id_token", "auth_token", "x-plex-token",
        "client_secret", "secret", "password", "passwd", "pwd",
        "sig", "signature", "x-amz-signature", "x-amz-security-token",
    ];

    private readonly FrozenSet<string> names;

    /// <summary>Initializes a new instance of the <see cref="SensitiveQueryMasker"/> class.</summary>
    /// <param name="additionalNames">Names masked in addition to <see cref="BuiltInNames"/>; blank ones are ignored.</param>
    public SensitiveQueryMasker(IEnumerable<string> additionalNames)
    {
        ArgumentNullException.ThrowIfNull(additionalNames);
        names = additionalNames
            .Where(static name => !string.IsNullOrWhiteSpace(name))
            .Select(static name => name.Trim())
            .Concat(BuiltInNames)
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Masks the sensitive values of a request query string.</summary>
    /// <param name="query">The query string, with its leading <c>?</c>.</param>
    /// <returns>The masked query string; the same instance when nothing is masked.</returns>
    public string MaskQuery(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MaskRange(query, query.StartsWith('?') ? 1 : 0, query.Length);
    }

    /// <summary>Masks the sensitive values in the query part of a URL.</summary>
    /// <param name="url">The URL as received; it need not be valid.</param>
    /// <returns>The masked URL; the same instance when nothing is masked.</returns>
    public string MaskUrl(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        int question = url.IndexOf('?', StringComparison.Ordinal);
        if (question < 0)
        {
            return url;
        }

        int fragment = url.IndexOf('#', question);
        return MaskRange(url, question + 1, fragment < 0 ? url.Length : fragment);
    }

    private string MaskRange(string text, int start, int end)
    {
        StringBuilder? masked = null;
        int copied = 0;
        while (start < end)
        {
            int separator = text.IndexOf('&', start, end - start);
            int partEnd = separator < 0 ? end : separator;
            int equals = text.IndexOf('=', start, partEnd - start);
            if (equals >= 0 && equals + 1 < partEnd && IsSensitive(text[start..equals]))
            {
                masked ??= new StringBuilder(text.Length);
                masked.Append(text, copied, equals + 1 - copied).Append(Mask);
                copied = partEnd;
            }

            start = partEnd + 1;
        }

        return masked is null ? text : masked.Append(text, copied, text.Length - copied).ToString();
    }

    private bool IsSensitive(string encodedName) =>
        names.Contains(Uri.UnescapeDataString(encodedName.Replace('+', ' ')));
}
