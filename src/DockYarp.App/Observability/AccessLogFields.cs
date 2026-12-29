namespace DockYarp.App.Observability;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

using Microsoft.AspNetCore.Http;

using Yarp.ReverseProxy.Model;

/// <summary>The access-log field catalog and the operator-selectable field projection.</summary>
/// <remarks>The <see cref="Select"/> projection is pure so it can be unit tested without an HTTP context.</remarks>
public static partial class AccessLogFields
{
    /// <summary>The field names available for selection, in catalog order.</summary>
    public static readonly ImmutableArray<string> Names =
    [
        "Method", "Scheme", "Host", "Path", "Query", "Protocol",
        "RemoteIp", "UserAgent", "Referer", "StatusCode", "ElapsedMs",
        "RouteId", "ClusterId", "Destination",
    ];

    /// <summary>Builds the full field catalog (name → value) for a handled request.</summary>
    /// <param name="context">The request context.</param>
    /// <param name="elapsedMs">The elapsed time in milliseconds.</param>
    /// <param name="masker">Masks the credentials of the <c>Query</c> and <c>Referer</c> values.</param>
    /// <returns>The catalog entries in <see cref="Names"/> order, request-derived values masked then escaped.</returns>
    public static IReadOnlyList<KeyValuePair<string, object>> Build(
        HttpContext context, double elapsedMs, SensitiveQueryMasker masker)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(masker);
        HttpRequest request = context.Request;
        IReverseProxyFeature? proxy = context.Features.Get<IReverseProxyFeature>();
        return
        [
            new("Method", Escape(request.Method)),
            new("Scheme", request.Scheme),
            new("Host", Escape(request.Host.Host)),
            new("Path", Escape(request.Path.Value ?? string.Empty)),
            new("Query", Escape(masker.MaskQuery(request.QueryString.Value ?? string.Empty))),
            new("Protocol", Escape(request.Protocol)),
            new("RemoteIp", FormatAddress(context.Connection.RemoteIpAddress)),
            new("UserAgent", Escape(request.Headers.UserAgent.ToString())),
            new("Referer", Escape(masker.MaskUrl(request.Headers.Referer.ToString()))),
            new("StatusCode", context.Response.StatusCode),
            new("ElapsedMs", elapsedMs),
            new("RouteId", proxy?.Route.Config.RouteId ?? string.Empty),
            new("ClusterId", proxy?.Route.Cluster?.ClusterId ?? string.Empty),
            new("Destination", proxy?.ProxiedDestination?.Model.Config.Address ?? string.Empty),
        ];
    }

    /// <summary>Formats a client address for the log, writing an IPv4-mapped IPv6 address as plain IPv4.</summary>
    /// <param name="address">The client address, or <see langword="null"/> when unknown.</param>
    /// <returns>The formatted address, or an empty string when unknown.</returns>
    /// <remarks>Kestrel listens dual-stack, so an IPv4 client arrives as <c>::ffff:a.b.c.d</c>.</remarks>
    public static string FormatAddress(IPAddress? address) => address switch
    {
        null => string.Empty,
        { IsIPv4MappedToIPv6: true } => address.MapToIPv4().ToString(),
        _ => address.ToString(),
    };

    /// <summary>Replaces each control character of a request-derived value with a <c>\xNN</c> escape.</summary>
    /// <param name="value">The value to log.</param>
    /// <returns>The escaped value; the same instance when it holds no control character.</returns>
    /// <remarks>
    /// Kestrel decodes <c>%0A</c>, <c>%0D</c> and <c>%1B</c> in the path, so without this a client could inject
    /// fake log lines or terminal sequences. Every <c>Cc</c> code point is at most <c>U+009F</c>, so two hex
    /// digits suffice; this is nginx's escaping style.
    /// </remarks>
    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return ControlCharacters().Replace(
            value,
            static match => string.Create(CultureInfo.InvariantCulture, $"\\x{(int)match.Value[0]:X2}"));
    }

    /// <summary>Projects the catalog to the named fields, in order (canonical-cased; unknown names skipped).</summary>
    /// <param name="catalog">The full field catalog.</param>
    /// <param name="fields">The operator-selected field names.</param>
    /// <returns>The selected fields, in the requested order.</returns>
    public static IReadOnlyList<KeyValuePair<string, object>> Select(
        IReadOnlyList<KeyValuePair<string, object>> catalog, IReadOnlyList<string> fields)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(fields);

        List<KeyValuePair<string, object>> selected = new(fields.Count);
        foreach (string field in fields)
        {
            KeyValuePair<string, object> match = catalog.FirstOrDefault(
                entry => string.Equals(entry.Key, field, StringComparison.OrdinalIgnoreCase));
            if (match.Key is not null)
            {
                selected.Add(match);
            }
        }

        return selected;
    }

    /// <summary>Renders the selected fields as a compact <c>key=value</c> message.</summary>
    /// <param name="state">The selected fields.</param>
    /// <param name="exception">Unused; present for the logging formatter signature.</param>
    /// <returns>The rendered log message.</returns>
    public static string Format(IReadOnlyList<KeyValuePair<string, object>> state, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(state);
        return string.Join(' ', state.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key}={entry.Value}")));
    }

    // A single-character class cannot backtrack, so the timeout is only a safety net required by the analyzers.
    [GeneratedRegex(@"\p{Cc}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ControlCharacters();
}
