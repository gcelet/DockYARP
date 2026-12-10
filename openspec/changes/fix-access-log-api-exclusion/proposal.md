# Proposal

## Why

The access log skips every request whose path starts with `/api` or `/metrics`, on every host. Since
`isolate-admin-api`, the admin API and `/metrics` answer only on `AdminApi:Host`; on every other host those paths are
proxied to backends. That backend traffic is proxied but never logged. Found while wiring CrowdSec on a real
deployment: brute force against a backend's API (`401` on `/api/...`) was invisible in DockYarp's access log, so the
detection had to fall back to each application's own log.

Operators cannot fix it by configuration. The .NET configuration binder appends configured array items to the array
the options class already holds, so `AccessLog__ExcludedPathPrefixes__0=/static` gives
`["/metrics", "/api", "/static"]`, and `/api` can never be removed.

The `RemoteIp` field has a second defect: Kestrel listens dual-stack, so an IPv4 client shows up as
`::ffff:203.0.113.7`. Every log parser has to strip the prefix.

## What Changes

- **Exclusion by what served the request.** DockYarp's own Prometheus scrape endpoint is never logged (it is scraped
  every few seconds and carries no client activity). A proxied request is always logged, whatever its path,
  including `/api/...` and `/metrics` on a backend host. Requests to the admin API are now logged too: a wrong
  API key is a security event worth seeing.
- **`AccessLog:ExcludedPathPrefixes` defaults to empty.** It stays available for operators who want to drop paths;
  with an empty default the configured items are the whole list.
- **`RemoteIp` normalization.** An IPv4-mapped IPv6 address is written as plain IPv4. A genuine IPv6 address is
  unchanged.
- Docs: `configuration.md` (`ExcludedPathPrefixes` default and meaning), `features.md` (access log), `docs/admin-api.md`.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `admin-api`: `Access logging` no longer names `/api` as an excluded prefix. A new `Access-log exclusions`
  requirement states that exclusion depends on the serving endpoint and that operator prefixes replace an empty
  default. A new `Access-log client address` requirement covers the IPv4 normalization.

## Impact

- **Code**: `src/DockYarp.App/Observability/` — `AccessLogOptions` (empty default), `AccessLogMiddleware` (endpoint
  metadata check after `next`), `AccessLogFields` (address normalization), `AdminEndpointMapping` (marks the scrape
  endpoint). No change to `DockYarp.Core`, `DockYarp.AdminApi`, or the label surface.
- **Tests**: `tests/DockYarp.IntegrationTests` (`AccessLogMiddlewareTests`, `AccessLogFieldsTests`, plus a
  `WebApplicationFactory` test with a proxied `/api` path and the scrape endpoint).
- **Behavior**: more entries than before — proxied `/api` and `/metrics` traffic on backend hosts and admin API
  calls. An operator who relied on the old default to hide a path sets `AccessLog:ExcludedPathPrefixes`. The
  `RemoteIp` value changes form for IPv4 clients; a parser that strips `::ffff:` keeps working.
