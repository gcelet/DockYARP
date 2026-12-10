---
id: enrich-access-log-defaults
capability: admin-api
agent: AG-AA
tier: B-runtime
priority: medium
nginx-proxy: parity (nginx-proxy's default log format includes the client address and the upstream)
provenance: 2026-12-10 CrowdSec integration on a real deployment, after fix-access-log-api-exclusion
status: backlog
---

## Why
Security tooling needs the client IP in every access-log entry. Today the default entry (no `AccessLog:Fields`)
has no client IP, so every operator must configure a full field list just to get it. With `AccessLog:Fields` and
the JSON console formatter, `State.Message` is `System.Collections.Generic.List...` instead of the rendered
message. There is also no field telling which application answered.

## Current state
- Default entry: the source-generated `AccessLog.Request` message (method, scheme, host, path, status, elapsed).
- Custom fields: `logger.Log(..., List<KeyValuePair<string, object>>, ..., AccessLogFields.Format)`; the JSON
  formatter writes the state's `ToString()` as `Message` in `State`.
- `IReverseProxyFeature` (route, cluster, proxied destination) is available after `next()` but not logged.

## Proposed change (sketch)
- Add `RemoteIp` to the default entry.
- Wrap the selected fields in a state type whose `ToString()` is the rendered message.
- Add catalog fields for the route, cluster and destination that served the request (empty when not proxied).

## Acceptance criteria (→ scenarios)
- **WHEN** no `AccessLog:Fields` is configured **THEN** the entry includes the client IP.
- **WHEN** `AccessLog:Fields` is set and the JSON formatter is used **THEN** `State.Message` is the rendered
  message.
- **WHEN** a request is proxied **THEN** the cluster (and route, destination) fields can be selected.

## Notes / risks / references
- Depends on `fix-access-log-api-exclusion` (same files).
- Adding a field to the default message changes its text: check log parsers in the docs and e2e.
