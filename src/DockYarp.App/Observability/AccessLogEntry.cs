namespace DockYarp.App.Observability;

using System;
using System.Collections;
using System.Collections.Generic;

/// <summary>The logging state of a custom-field access-log entry.</summary>
/// <param name="fields">The selected fields, in the configured order.</param>
/// <remarks>
/// Structured formatters (the JSON console formatter) write the state's <see cref="ToString"/> as its message and
/// then each pair, so the state must render the <c>key=value</c> line rather than a collection type name.
/// </remarks>
public sealed class AccessLogEntry(IReadOnlyList<KeyValuePair<string, object>> fields)
    : IReadOnlyList<KeyValuePair<string, object>>
{
    private readonly IReadOnlyList<KeyValuePair<string, object>> fields =
        fields ?? throw new ArgumentNullException(nameof(fields));

    /// <inheritdoc />
    public int Count => fields.Count;

    /// <inheritdoc />
    public KeyValuePair<string, object> this[int index] => fields[index];

    /// <summary>Renders the entry for a logging formatter delegate.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="exception">Unused; present for the logging formatter signature.</param>
    /// <returns>The rendered <c>key=value</c> line.</returns>
    public static string Render(AccessLogEntry entry, Exception? exception)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.ToString();
    }

    /// <inheritdoc />
    public IEnumerator<KeyValuePair<string, object>> GetEnumerator() => fields.GetEnumerator();

    /// <summary>Returns the rendered <c>key=value</c> line.</summary>
    /// <returns>The rendered access-log line.</returns>
    public override string ToString() => AccessLogFields.Format(fields, null);

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
