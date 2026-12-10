---
id: enrich-access-log-defaults
capability: admin-api
agent: AG-AA
tier: B-runtime
priority: high
nginx-proxy: parity (nginx-proxy's default log format includes the client address and the upstream; nginx escapes control characters in logged values)
provenance: 2026-12-10 CrowdSec integration on a real deployment, after fix-access-log-api-exclusion; log forging raised by CodeQL cs/log-forging on PR #81
status: proposed
---

## Why
Security tooling needs the client IP in every access-log entry. Today the default entry (no `AccessLog:Fields`)
has no client IP, so every operator must configure a full field list just to get it. With `AccessLog:Fields` and
the JSON console formatter, `State.Message` is `System.Collections.Generic.List...` instead of the rendered
message. There is also no field telling which application answered.

The access log is also open to **log forging**: Kestrel decodes percent-encoded control characters in the path
(`/a%0Ab` reaches `Request.Path` as `/a` + LF + `b`; `%0D` and `%1B` too, only `%00` is rejected), and the value is
logged as is. With a text formatter, a client can inject a fake log line, for example one that makes a log-based
ban tool (fail2ban, CrowdSec) blame another IP. CodeQL reports it as `cs/log-forging` (alerts #1 and #2).

## Current state
- Default entry: the source-generated `AccessLog.Request` message (method, scheme, host, path, status, elapsed).
- Custom fields: `logger.Log(..., List<KeyValuePair<string, object>>, ..., AccessLogFields.Format)`; the JSON
  formatter writes the state's `ToString()` as `Message` in `State`.
- `IReverseProxyFeature` (route, cluster, proxied destination) is available after `next()` but not logged.
- No escaping of request-derived values anywhere in the access log.

## Proposed change (sketch)
- Add `RemoteIp` to the default entry.
- Wrap the selected fields in a state type whose `ToString()` is the rendered message.
- Add catalog fields for the route, cluster and destination that served the request (empty when not proxied).
- Escape control characters in every request-derived value before it is logged.

## Acceptance criteria (→ scenarios)
- **WHEN** no `AccessLog:Fields` is configured **THEN** the entry includes the client IP.
- **WHEN** `AccessLog:Fields` is set and the JSON formatter is used **THEN** `State.Message` is the rendered
  message.
- **WHEN** a request is proxied **THEN** the cluster (and route, destination) fields can be selected.
- **WHEN** a request path contains `%0A` (or another control character) **THEN** the logged value contains no raw
  control character, in the default entry and in every selected field, so one request always gives one log line.

## Notes / risks / references
- Adding a field to the default message changes its text: check log parsers in the docs and tests.
- CodeQL treats `string.Replace` / `Regex.Replace` / `ReplaceLineEndings` as log-forging sanitizers.
