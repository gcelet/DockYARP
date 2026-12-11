---
id: add-discovery-failure-alerting
capability: docker-discovery
agent: AG-DD
tier: A-structural
priority: medium
status: backlog
nginx-proxy: (internal finding — production incident 2026-12-11, no parity row)
provenance: production incident 2026-12-11 (follow-up of add-doc-socket-proxy-stale-mount)
---

## Why
When the Docker watch keeps failing, DockYarp keeps serving the routes it already has in memory, but discovery
is frozen: new containers, label changes and ACME for new hosts are all ignored. In the 2026-12-11 incident
(a stale socket-proxy mount after a Docker upgrade) this lasted about 5 h and about 600 reconnect attempts, and
nothing reported it. The only trace was a repeated **Warning** log line.
[[add-doc-socket-proxy-stale-mount]] fixes the deployment cause. This item makes **any** prolonged discovery
outage visible, whatever its cause: proxy down, socket permissions, daemon unreachable or network split.

## nginx-proxy behavior
N/A — internal finding. docker-gen gives no equivalent signal either. No `parity.md` row.

## DockYarp today
- `DockerDiscoveryService` retries with exponential backoff (`Docker:InitialReconnectDelay` 1 s →
  `Docker:MaxReconnectDelay` 30 s) and logs every failure at **Warning**: `Docker watch ended or failed
  (attempt {Attempt}); reconnecting in {Delay}.` (`DiscoveryLog`). Each attempt looks the same, whether it is
  the 1st or the 600th.
- `DiscoveryHealthState` holds a single `Connected` bool. It does not record when the outage started or how many
  attempts failed in a row.
- `GET /api/health` reports `Degraded` / `discovery: disconnected` as soon as the watch drops, but only when
  the admin API is enabled (`AdminApi:Surface` is `Disabled` by default) and only with the API key.
- `/metrics` (`DockYarpMetrics`) exposes `dockyarp.routes` / `dockyarp.clusters` / `dockyarp.endpoints` gauges
  and nothing about discovery. It also sits behind the admin surface.
- The runtime image is `aspnet:*-chiseled` (no shell, no `wget`/`curl`), so a compose or Dockerfile
  `HEALTHCHECK` cannot probe anything today.

## Proposed change (sketch)
1. **Track outage state**: extend `DiscoveryHealthState` with the time of the last successful connection (or the
   start of the outage) and the number of consecutive failed attempts. Reset both on `MarkConnected`.
2. **Escalate the log**: keep the per-attempt Warning, but once the outage exceeds a threshold (e.g.
   `Docker:DisconnectedErrorThreshold`, default about 5 min) log once at **Error**:
   `Docker discovery has been disconnected for {Duration} ({Attempts} attempts); new containers and label changes
   are not being applied.` Then repeat it at a low rate (e.g. every 30 min), so log alerting rules catch it
   without flooding. On recovery, log at Information with the outage duration.
3. **Metrics**: add `dockyarp.discovery.connected` (0/1 gauge) and `dockyarp.discovery.consecutive_failures`
   (gauge), or a `dockyarp.discovery.disconnected_seconds` gauge, for Prometheus alerting.
4. **Health surface reachable without the admin API** (to decide in design):
   - option A: a minimal, unauthenticated `GET /healthz` (or `/livez` + `/readyz`) using ASP.NET Core health checks.
     It returns 200 / `Degraded` or 503 once the threshold is exceeded, bound to a configurable host/port so it is
     not exposed publicly. Decide whether "degraded" should fail the probe: a failing Docker healthcheck does not
     restart the container, but orchestrators and uptime monitors can alert on it;
   - option B: a built-in probe mode (`dotnet DockYarp.App.dll --healthcheck`, or a tiny bundled probe binary),
     so the chiseled image can declare a Dockerfile `HEALTHCHECK` without a shell. That shows `unhealthy` in
     `docker ps` and in monitoring tools.
5. **Docs**: document the new log, the metrics and the health endpoint/probe in `features.md` and
   `configuration.md`, and link them from the troubleshooting section added by
   [[add-doc-socket-proxy-stale-mount]].

## Acceptance criteria (→ scenarios)
- **WHEN** the Docker watch has failed continuously for longer than the configured threshold **THEN** DockYarp
  logs one Error-level event stating the outage duration, the attempt count and the impact, and keeps retrying.
- **WHEN** the outage keeps going **THEN** the Error event repeats at a bounded rate, not on every attempt.
- **WHEN** discovery reconnects after an escalated outage **THEN** an Information event reports the recovery and
  the total outage duration, and the failure counters reset.
- **WHEN** metrics are scraped **THEN** a discovery-connected gauge and a consecutive-failure (or
  disconnected-duration) gauge reflect the current state.
- **WHEN** discovery is disconnected beyond the threshold **THEN** the chosen health surface (endpoint or probe)
  reports it without requiring the admin API to be enabled.
- **WHEN** Docker discovery is disabled **THEN** none of the above fires and health is not degraded.

## Notes / risks / references
- Choose the threshold to avoid false alarms on normal events: a brief proxy self-heal restart, a dockerd
  restart or a host reboot should stay at Warning.
- An unauthenticated health endpoint must not leak the configuration. Return only the status, and keep it
  off the public listeners by default (same binding concerns as the admin surface).
- Option B (a probe in the image) affects image size and the AOT/trim warning budget (`docs/aot-readiness.md`).
  Check it before choosing.
- Unit-test the threshold and escalation with `TimeProvider` (already injected in `DockerDiscoveryService`).
  An e2e test (stop `dockerproxy`, wait, assert health/metric) is optional; see `docs/testing.md` before adding one.
