---
id: fix-access-log-api-exclusion
capability: admin-api
agent: AG-AA
tier: B-runtime
priority: high
nginx-proxy: parity (nginx-proxy logs every proxied request, whatever its path)
provenance: 2026-12-10 found while wiring CrowdSec on a real deployment — backend /api traffic never reached the access log
status: proposed
---

## Why
The access log skips every request whose path starts with `/api` or `/metrics`, on **every host**. Since
`isolate-admin-api`, the admin API and `/metrics` answer only on `AdminApi:Host`; on other hosts those paths are
proxied to backends. Their traffic is proxied but never logged, so security tooling reading the access log
(CrowdSec, fail2ban) cannot see brute force on a backend's API (`401` on `/api/...`). Operators cannot work around
it: the .NET configuration binder appends configured array items to the code default, so `/api` cannot be removed
via `AccessLog__ExcludedPathPrefixes__0`.

The `RemoteIp` field also renders IPv4 clients as IPv4-mapped IPv6 (`::ffff:203.0.113.7`), because Kestrel listens
dual-stack. Log parsers then have to strip the prefix themselves.

## Current state
- `AccessLogOptions.ExcludedPathPrefixes` defaults to `["/metrics", "/api"]`;
  `AccessLogMiddleware.IsExcluded` matches the path only.
- `AccessLogFields.Build` writes `RemoteIpAddress.ToString()` as is.

## Proposed change (sketch)
- Decide exclusion by what served the request: DockYarp's own Prometheus scrape endpoint is not logged; anything
  proxied is logged whatever its path. `ExcludedPathPrefixes` defaults to empty (binder append becomes harmless).
- Normalize IPv4-mapped addresses in `RemoteIp` to plain IPv4.

## Acceptance criteria (→ scenarios)
- **WHEN** a request to `/api/...` on a backend host is proxied **THEN** it is in the access log.
- **WHEN** the Prometheus scrape endpoint serves a request **THEN** it is not logged.
- **WHEN** an operator sets `AccessLog__ExcludedPathPrefixes__0=/static` **THEN** only `/static` is excluded.
- **WHEN** an IPv4 client connects over a dual-stack listener **THEN** `RemoteIp` is `203.0.113.7`, not
  `::ffff:203.0.113.7`.

## Notes / risks / references
- Follow-up `enrich-access-log-defaults` (client IP in the default entry, JSON `State.Message`, route/cluster
  fields).
- Out of scope: `X-Real-IP`/`X-Forwarded-For` sent to backends carry the same `::ffff:` form
  (`ForwardedHeadersTransform`). Worth its own item if a backend shows it.
