---
id: fix-dead-destination-failover
capability: yarp-dynamic-config
agent: AG-RP
tier: A-structural
priority: high
status: proposed
nginx-proxy: upstream failover — `proxy_next_upstream error timeout` (default) + passive `max_fails=1 fail_timeout=10s`
provenance: 2026-12-10 real-server incident — an OIDC login flow failed behind DockYarp (intermittent 502) and worked unchanged behind nginx-proxy
---

## Why
When several containers share a `VIRTUAL_HOST`, DockYarp aggregates them into one cluster (replica aggregation)
and load-balances across every destination. If one of them does not listen on the target port, DockYarp keeps
it in rotation forever: roughly one request in two gets `502 Bad Gateway` (`HttpRequestException: Connection
refused`, logged by `Yarp.ReverseProxy.Forwarder.HttpForwarder`). A multi-request flow such as an OIDC login
(discovery document, authorize, login flow page…) is then almost certain to break.

Real case: an app shipped as two containers from the same image (a server and a background worker) where both
received the same `VIRTUAL_HOST`/`VIRTUAL_PORT`/`LETSENCRYPT_HOST` environment. The image exposes the port, the
worker reports Docker health `healthy`, so health-aware selection keeps it, but only the server listens.
nginx-proxy builds the same two-server `upstream`, yet the setup works there: nginx retries a refused connection
on the next upstream server transparently and marks the failed one down for `fail_timeout`. The misconfiguration
is masked; with DockYarp it is a hard outage.

## nginx-proxy behavior
- `proxy_next_upstream error timeout` is nginx's default: a connection error (or a timeout while connecting /
  before the response header) makes nginx try the next server in the upstream for the same request. Non-idempotent
  requests are not retried once they were sent upstream (nginx ≥ 1.9.13).
- Passive failure marking: `max_fails=1`, `fail_timeout=10s` by default — a server with one failure is skipped
  for 10 s, then tried again.
- No active probing in open-source nginx.

## DockYarp current state
- Docker-discovered clusters carry **no** `HealthCheck` at all: `YarpConfigMapper.BuildHealth` only maps a
  health config when the model has one, and the label/env mapping never sets it (only the static-config source
  can). So YARP's passive health check (`TransportFailureRate`) is not active for Docker routes.
- YARP itself never retries a failed request on another destination.
- Docker health-aware selection (`docker-discovery`) does not help when the dead container reports `healthy` or
  declares no health check.

## Proposed change (sketch)
1. **Passive health by default for Docker clusters** — enable YARP passive health (`TransportFailureRate` or a
   custom "consecutive transport failures" policy closer to nginx's `max_fails=1`) with a reactivation period
   (nginx-like ~10 s), so a destination that refuses connections leaves rotation and is retried later.
2. **Retry on connect failure** — when forwarding fails *before any byte reached the backend* (connect refused /
   connect timeout, `ForwarderError.Request` with no request sent), re-pick another available destination and
   forward the same request again, bounded (e.g. at most once per other destination). Safe for any method since
   the backend never saw the request; the request body must not have been consumed. Needs design: YARP has no
   built-in retry — options are a middleware around `IHttpForwarder`/the proxy pipeline, or a
   `DelegatingHandler` on the forwarder `HttpClient` that fails over between destinations.
3. Decide whether either behavior is configurable (global key and/or `DOCKYARP_*` label) and what the defaults
   are — parity argues for on by default.
4. Docs: `features.md` (load balancing / failover) + `configuration.md` for any new key; `labels-reference.md`
   if a label is added. Mention the troubleshooting hint (two containers on one `VIRTUAL_HOST`).

## Acceptance criteria
- A cluster with one live and one connection-refusing destination answers every request successfully (no `502`
  reaches the client), including the first request that hits the dead destination.
- After a transport failure, the dead destination stops receiving new requests for the reactivation period, then
  is probed again; once it listens, it receives traffic again.
- When **all** destinations refuse connections, the client still gets `502` (no infinite retry loop).
- A failure *after* the request was sent to the backend (e.g. reset mid-response) is not retried.
- Unit tests for the retry decision + health policy mapping; one e2e scenario (two containers on one
  `VIRTUAL_HOST`, one not listening), recorded in the `docs/testing.md` coverage map.

## Notes / risks / references
- Retrying a request with a body: only possible if the body was not read yet — verify YARP's behavior on connect
  failure before relying on it; otherwise restrict retry to body-less requests or buffer within a limit.
- YARP passive health doc: `TransportFailureRateHealthPolicy` (failure rate over a window, needs minimal
  throughput — may not react to a single failure; a custom `IPassiveHealthCheckPolicy` may be needed).
- Related follow-up (separate item, not this one): YARP's `Proxying to …` log writes full URLs with query strings
  at `Information`, so backend API keys passed in the query end up in the logs.
