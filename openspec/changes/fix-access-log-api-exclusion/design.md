# Design

## Context

See `proposal.md` for the incident.

- `refine-access-logging` (2026-07-23) added `ExcludedPathPrefixes = ["/metrics", "/api"]` to keep admin and
  metrics traffic out of the log. At that time `/api` and `/metrics` were DockYarp's own endpoints on every host.
- `isolate-admin-api` (2026-08-13) put `RequireHost(AdminApi:Host)` on the `/api` group and on the scrape endpoint.
  On other hosts those paths fall through to YARP. The path-only exclusion was not revisited, so it now hides
  backend traffic.
- `AccessLogMiddleware` runs first in the pipeline (`Program.cs`) and checks the path before calling `next`.
- `ConfigurationBinder` binds an array property by copying the existing items and adding the configured ones after
  them. A non-empty default can therefore never be shortened through configuration.
- Kestrel binds dual-stack, so `Connection.RemoteIpAddress` is `::ffff:a.b.c.d` for an IPv4 client.

## Goals / Non-Goals

**Goals:**
- Log every proxied request, whatever its path.
- Keep the scrape endpoint out of the log, without relying on its path.
- Let operators define the full exclusion list.
- Plain IPv4 in `RemoteIp`.

**Non-Goals:**
- Client IP in the default entry, JSON `State.Message`, route/cluster fields: follow-up `enrich-access-log-defaults`.
- `X-Real-IP` / `X-Forwarded-For` sent to backends (same `::ffff:` form): separate concern, not in the access log.
- Host-scoped operator exclusions. A configured prefix applies on every host, as documented.

## Decisions

### D1 — Exclude by endpoint metadata
A sealed marker `AccessLogExclusion` (in `DockYarp.App.Observability`, with a static `Instance`) is added as
metadata on the scrape endpoint in `AdminEndpointMapping` (`metrics.WithMetadata(AccessLogExclusion.Instance)`).
`AccessLogMiddleware` decides after `next` returns: it skips the entry when
`context.GetEndpoint()?.Metadata.GetMetadata<AccessLogExclusion>()` is not null. Deciding after `next` does not
depend on where routing runs in the pipeline. The timing cost is a `Stopwatch` timestamp on scrape requests.

The marker lives in `DockYarp.App`, which maps the scrape endpoint itself, so no other project changes.

Alternatives: keep a path rule but scope it to `AdminApi:Host` (breaks when `AdminApi:Host` is unset, where
`/api` is still DockYarp's on every host, and duplicates the routing decision); `DisableHttpMetrics`-style built-in
metadata (none exists for logging).

### D2 — Admin API and dashboard are logged
Only the scrape endpoint gets the marker. Admin API and dashboard requests are logged like any other request. They
are rare, made by a person or a script, and a rejected API key is exactly what security tooling wants to see. This
reverses part of `refine-access-logging`, whose reason (noise from DockYarp's own endpoints on every host) no
longer holds after `isolate-admin-api`. An operator who polls `/api/health` often can exclude it with a prefix.

### D3 — Empty default for `ExcludedPathPrefixes`
`AccessLogOptions.ExcludedPathPrefixes` defaults to `[]`. With an empty array the binder's append gives exactly the
configured items. The path check stays as is (`StartsWithSegments`, ordinal ignore case), applied before `next`.

### D4 — Address normalization
A small static helper formats the client address: `IsIPv4MappedToIPv6 ? MapToIPv4().ToString() : ToString()`, and
empty for `null`. `AccessLogFields.Build` uses it for `RemoteIp`. No other caller changes in this item.

## Risks / Trade-offs

- [More log volume: backend `/api` and `/metrics` paths and admin calls] → That traffic is real client activity;
  it was missing, not noise. Operators can still exclude prefixes.
- [A parser relied on `::ffff:`] → Unlikely; the usual parser strips it, and stripping is a no-op on plain IPv4.
- [The scrape endpoint moves or a second one appears] → The marker travels with the endpoint mapping, not with a
  path string. An integration test pins the scrape endpoint exclusion.
