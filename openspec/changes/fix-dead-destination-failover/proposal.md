# Proposal

## Why

When several containers share a `VIRTUAL_HOST`, DockYarp load-balances across all of them. If one does not listen
on the target port, it stays in rotation forever and about one request in two fails with `502 Bad Gateway`. A
multi-request flow such as an OIDC login then breaks. nginx-proxy builds the same upstream but masks the problem: by
default it retries a refused connection on the next server (`proxy_next_upstream error`) and skips the failed server
for 10 s (`max_fails=1 fail_timeout=10s`). Found on a real deployment: an app's server and worker containers shared
one env file, so both got the same `VIRTUAL_HOST`. Only the server listens, and the worker reports Docker health
`healthy`. Behind nginx-proxy everything works; behind DockYarp the login flow fails.

## What Changes

- **Connect-failure failover**: when a request cannot be forwarded because the connection to the selected
  destination could not be established (refused, unreachable, name not resolved), DockYarp
  forwards the same request to another available destination of the cluster, trying each destination at most once.
  A failure after the request was sent to a backend is never retried. When no destination accepts the connection,
  the client still gets `502`.
- **Passive health on every cluster**: a destination with a connect failure is taken out of rotation for a
  reactivation period of 10 s (nginx's `fail_timeout`), then gets traffic again. If every destination is out,
  traffic goes to all of them (no self-inflicted `503`). This applies to Docker-discovered and static clusters
  alike. Today Docker clusters have no health check at all.
- The opt-in active health check config (static clusters) keeps working. Its passive half switches from YARP's
  `TransportFailureRate` policy, which needs ≥ 10 requests per minute before it reacts, to the same
  connect-failure policy.
- Docs: `features.md` (load balancing → failover behavior, troubleshooting hint for two containers on one
  `VIRTUAL_HOST`); `docs/testing.md` coverage map for the new e2e.

No new configuration key or label. The behavior is always on, matching nginx-proxy defaults.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `yarp-dynamic-config`: `Backend health checks` changes so passive health is on for every cluster, with a
  connect-failure policy and a 10 s reactivation. A new `Connect-failure failover` requirement covers retrying
  the request on another destination.

## Impact

- **Code**: `src/DockYarp.App/ReverseProxy/` — `YarpConfigMapper.BuildHealth` (always emit passive config), a
  custom passive health policy, a failover middleware in the proxy pipeline (`Program.cs`: `MapReverseProxy()`
  becomes an explicit pipeline). No change to `DockYarp.Core`, `DockYarp.Docker`, or the label surface.
- **Tests**: `tests/DockYarp.IntegrationTests` (it holds the `DockYarp.App` tests: mapper, policy, failover
  middleware over `WebApplicationFactory` with one dead and one live destination); one e2e in `tests/DockYarp.E2E.Tests`
  (two containers on one `VIRTUAL_HOST`, one not listening).
- **Docs**: `docs-site/content/en/docs/features.md`, `docs/testing.md`; `openspec/backlog/parity.md` row.
- **Behavior**: traffic to a cluster with a dead destination is no longer affected. One extra connect attempt
  happens per request that hits the dead destination before it is marked down (a refused connect costs about
  1 ms on a local network).
