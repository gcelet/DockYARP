# Proposal

## Why

The access log is the input of log-based security tools (CrowdSec, fail2ban). Wiring CrowdSec on a real deployment
showed four gaps after `fix-access-log-api-exclusion`:

- The default entry (no `AccessLog:Fields`) has no client address, so every operator must configure a full field
  list to get the one value such tools need.
- With `AccessLog:Fields` and the JSON console formatter, `State.Message` is `System.Collections.Generic.List...`,
  the state's type name, instead of the rendered line.
- No field says which application answered.
- **Log forging.** Kestrel decodes percent-encoded control characters in the path: `/a%0Ab` reaches
  `Request.Path` as `/a`, a line feed, then `b` (`%0D` and `%1B` too; only `%00` is rejected — checked against a
  real Kestrel). The value is logged as is. With a text formatter a client can write a fake log line, for example
  one that makes a ban tool blame another IP, or inject terminal escape sequences. CodeQL reports it as
  `cs/log-forging` (open alert on `develop` since August, raised again on PR #81).

## What Changes

- **Client address in the default entry.** The message becomes
  `{RemoteIp} {Method} {Scheme}://{Host}{Path} responded {StatusCode} in {ElapsedMs} ms`, client first as in the
  nginx combined format. The rest of the text is unchanged, so a parser that matches `... responded ...` keeps
  working.
- **Rendered message for custom fields.** The selected fields are passed as a state type whose `ToString()` is the
  rendered `key=value` line.
- **Serving application fields.** New catalog fields `RouteId`, `ClusterId`, `Destination` (the destination
  address, e.g. `http://172.18.0.5:8080`), empty when DockYarp answered itself. Not in the default entry.
- **Control-character escaping.** Every request-derived value is escaped before logging: each control character
  becomes `\xNN` (nginx's escaping style). Values without control characters are logged unchanged, without
  allocating.
- Docs: `features.md` (default line, new fields, escaping), `configuration.md` (`Fields` catalog),
  `docs/admin-api.md`.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `admin-api`: `Access logging` adds the client address to the default entry. New requirements cover the serving
  application fields, the rendered message for custom fields, and control-character escaping.

## Impact

- **Code**: `src/DockYarp.App/Observability/` — `AccessLog` (message template), `AccessLogFields` (new fields,
  escaping), `AccessLogMiddleware`, a new state type. No other project changes.
- **Tests**: `tests/DockYarp.IntegrationTests` (`AccessLogFieldsTests`, `AccessLogMiddlewareTests`,
  `AccessLogIntegrationTests`).
- **Behavior**: the default line gains a leading client address. Logged values that contained control characters
  now show `\xNN` escapes instead of raw characters. The JSON `State` of custom-field entries is unchanged apart from
  `Message`.
