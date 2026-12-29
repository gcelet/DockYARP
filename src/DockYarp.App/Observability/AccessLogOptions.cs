namespace DockYarp.App.Observability;

/// <summary>Options for per-request access logging.</summary>
public sealed class AccessLogOptions
{
    /// <summary>Gets or sets a value indicating whether an access-log entry is emitted per request.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the request path prefixes excluded from access logging, on every host.</summary>
    /// <remarks>
    /// Empty by default: the configuration binder appends configured items to the existing array, so a non-empty
    /// default could never be shortened. DockYarp's own scrape endpoint is excluded through
    /// <see cref="AccessLogExclusion"/> instead.
    /// </remarks>
    public string[] ExcludedPathPrefixes { get; set; } = [];

    /// <summary>Gets or sets the ordered access-log field selection; <see langword="null"/>/empty emits the default fields.</summary>
    /// <remarks>
    /// Names are chosen from <see cref="AccessLogFields.Names"/> (case-insensitive); unknown names are ignored.
    /// When set, each entry contains exactly the listed fields, in order — the structured analog of nginx <c>LOG_FORMAT</c>.
    /// </remarks>
    public string[]? Fields { get; set; }

    /// <summary>Gets or sets the query parameter names masked in addition to the built-in ones.</summary>
    /// <remarks>
    /// Applies to the <c>Query</c> and <c>Referer</c> fields; see <see cref="SensitiveQueryMasker.BuiltInNames"/>.
    /// </remarks>
    public string[] MaskedQueryParameters { get; set; } = [];
}
