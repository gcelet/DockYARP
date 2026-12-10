# Design

## Context

See `proposal.md` for the four gaps.

- `AccessLogMiddleware` writes either the source-generated `AccessLog.Request` message (default) or, with
  `AccessLog:Fields`, `logger.Log(..., List<KeyValuePair<string, object>>, ..., AccessLogFields.Format)`.
- `JsonConsoleFormatter` writes `Message` from the formatter delegate, and `State` from the state object: a
  `Message` property set to `state.ToString()`, then each pair when the state is an
  `IReadOnlyCollection<KeyValuePair<string, object>>`. A `List<>` state therefore shows its type name.
- YARP sets `IReverseProxyFeature` (route, cluster, `ProxiedDestination`) when the request enters the proxy
  endpoint's pipeline. Middleware that answers earlier (HTTPS redirect, ACME challenge, error pages for unmatched
  hosts) never sees it.
- Kestrel decodes `%0A`, `%0D`, `%1B` and other control characters in the path, and rejects `%00` with `400`
  (measured with a real Kestrel listener; `TestServer` skips that parsing). The query string stays encoded. Header
  values cannot carry CR/LF (Kestrel rejects them) but the same escaping is applied to them for one simple rule.
- CodeQL `cs/log-forging` treats calls to `string.Replace`, `string.Remove`, `string.ReplaceLineEndings` and
  `Regex.Replace` as sanitizers.

## Goals / Non-Goals

**Goals:**
- Client address in the default entry, without breaking parsers that match the rest of the line.
- A readable `State.Message` for custom-field entries.
- Optional fields naming the application that answered.
- No raw control character from a request in any access-log entry.

**Non-Goals:**
- Container names in the log (the destination address identifies the container; the id is a hash).
- Escaping backslash or non-ASCII text (no line or terminal effect).
- Client address behind another proxy (`X-Forwarded-For` trust): `RemoteIp` stays the connection's peer, or the
  PROXY protocol address when that is enabled.
- Escaping in DockYarp's other logs (YARP's own `Proxying to ...` information log is a separate item).

## Decisions

### D1 — Default message template
`{RemoteIp} {Method} {Scheme}://{Host}{Path} responded {StatusCode} in {ElapsedMs} ms`. The client comes first,
as in nginx's combined format; everything after it is unchanged. `RemoteIp` uses the existing
`AccessLogFields.FormatAddress` (plain IPv4 for mapped addresses). An unknown peer is written `-` in this line, as
nginx does, so the address is always the first token; the `RemoteIp` catalog field stays empty in that case.

### D2 — State type for custom fields
A sealed `AccessLogEntry` wraps the selected pairs and implements
`IReadOnlyList<KeyValuePair<string, object>>`; its `ToString()` returns the rendered `key=value` line
(`AccessLogFields.Format`). The middleware logs it with a static formatter `(entry, _) => entry.ToString()`.
Checked with the real `JsonConsoleFormatter` on .NET 10: the old `List` state gave
`State.Message = "System.Collections.Generic.List..."`; with `AccessLogEntry`, `Message` is the rendered line and
`State` holds only the selected fields (the formatter writes `State.Message` only when the state's `ToString()`
differs from the message).

### D3 — Serving application fields
`AccessLogFields.Build` reads `context.Features.Get<IReverseProxyFeature>()`: `RouteId` =
`Route.Config.RouteId`, `ClusterId` = `Route.Cluster?.ClusterId`, `Destination` =
`ProxiedDestination?.Model.Config.Address`. Each is an empty string when absent. They join the catalog after
`ElapsedMs`, and are not part of the default entry, to keep it short.

### D4 — Control-character escaping
A `[GeneratedRegex(@"\p{Cc}")]` and `Regex.Replace` with a static evaluator turn each control character into
`\xNN` (every `Cc` code point is at most `U+009F`, so two hex digits suffice). `Regex.Replace` returns the input
instance when nothing matches, so ordinary values cost a scan and no allocation. Applied to every request-derived
string: `Method`, `Host`, `Path`, `Query`, `Protocol`, `UserAgent`, `Referer` in the catalog, and method, host and
path in the default message. `Regex.Replace` is also a sanitizer CodeQL recognizes, so both `cs/log-forging`
alerts should close; if one stays open after the PR scan, it is reviewed by hand rather than worked around.

`\xNN` is nginx's escaping, so tools that already parse nginx logs read it.

## Risks / Trade-offs

- [The default line changes] → The only consumers in the repository are the integration tests; the docs show no
  exact line. The `... responded ...` suffix is unchanged. Release notes call it out (`fix`/`feat` commit body).
- [A client sends a literal `\x0A` text] → Logged as is. It is ambiguous for a human reader but creates no line
  break; escaping `\` too would change every Windows-like path for little gain.
- [Regex cost on the hot path] → Source-generated, one linear scan per value, no allocation without a match.
