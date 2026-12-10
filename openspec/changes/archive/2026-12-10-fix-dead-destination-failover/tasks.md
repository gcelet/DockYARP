# Tasks

## 1. Connect-failure classifier and passive health policy (AG-RP)

- [x] 1.1 Add `ConnectFailure.IsConnectFailure(HttpContext)` in `src/DockYarp.App/ReverseProxy/` (D1:
  `ForwarderError.Request` + `HttpRequestException.HttpRequestError` ∈ {`ConnectionError`, `NameResolutionError`}
  anywhere in the exception chain). Verify with unit tests in `tests/DockYarp.IntegrationTests`: refused → true,
  name resolution → true, `SecureConnectionError` → false, `ResponseHeaders`/`RequestTimedOut` → false, no error
  feature → false.
- [x] 1.2 Check how a connect timeout surfaces through `HttpForwarder` (`ConnectionError` vs cancellation) and
  record the result in `design.md` D1. Verify with a quick test against a non-routable address, or by reading the
  `SocketsHttpHandler` source.
- [x] 1.3 Implement `ConnectFailurePassiveHealthPolicy : IPassiveHealthCheckPolicy` (name
  `DockYarpConnectFailure`, D4: `SetPassive(Unhealthy, ReactivationPeriod ?? 10 s)` only on a connect failure) and
  register it in DI next to `AddReverseProxy`. Verify with unit tests using a fake `IDestinationHealthUpdater`:
  connect failure → one `SetPassive(Unhealthy, 10 s)`; `5xx` response, no error, or a non-connect error → no call.
- [x] 1.4 Change `YarpConfigMapper.BuildHealth` so every cluster gets
  `Passive { Enabled, Policy = DockYarpConnectFailure, ReactivationPeriod = 10 s }`, with `Active` mapped only when
  the core model asks for it. Verify in `YarpConfigMapperTests`: a cluster without `HealthCheck` gets passive
  health, `HealthCheckMapsToYarp` still passes, and its passive policy is `DockYarpConnectFailure`.

## 2. Failover middleware and proxy pipeline (AG-RP)

- [x] 2.1 Implement `ConnectFailoverMiddleware` (D2 loop + D3 read-tracking body wrapper, only when the request can
  have a body) with a source-generated `LoggerMessage` warning (D5). Verify with focused unit tests over a fake
  `next` that simulates a connect failure on the first destination: the second attempt sees the tried destination
  removed, the error feature is cleared and the status reset; no retry when `Response.HasStarted`, when body bytes
  were read, or when no destination is left.
- [x] 2.2 Replace `app.MapReverseProxy()` in `Program.cs` with the explicit pipeline (`UseSessionAffinity` →
  `ConnectFailoverMiddleware` → `UseLoadBalancing` → `UsePassiveHealthChecks`). Verify that the existing
  `ProxyIntegrationTests`, affinity tests and the whole `dotnet test DockYarp.slnx` suite stay green.
- [x] 2.3 Add integration tests in `tests/DockYarp.IntegrationTests` with a static/test config cluster made of one
  real Kestrel destination and one closed port, covering the spec scenarios: GET always `200` (repeat ≥ 10 times,
  zero `502`); `POST` body received intact by the live destination; a single `X-Forwarded-For` hop; all-dead
  cluster → `502`; single dead destination → `502` with one attempt; a destination that accepts and then resets →
  not retried; a `5xx` from a live destination is returned and does not exclude it.
- [x] 2.4 Check that a request routed after the first failure no longer attempts the dead destination (passive
  exclusion). Verify through the D5 warning count, or a connection counter on a listening-then-closed socket, in
  the integration test.

## 3. End-to-end and documentation (AG-RP / AG-DOC)

- [x] 3.1 Add the incident scenario to the e2e stack: a second backend in `tests/DockYarp.E2E.AppHost/BackendCatalog.cs`
  that shares an existing test `VIRTUAL_HOST` but declares a `VIRTUAL_PORT` nothing listens on, plus a
  `DiscoveryTests` method asserting N consecutive requests to that host all return `200`. Verify with
  `./build.ps1 E2E` (full suite green; runtime around the ~1m20-25s baseline).
- [x] 3.2 Update the `docs/testing.md` E2E coverage map with the new test row. Verify the row names the real
  class and method.
- [x] 3.3 Document the behavior in `docs-site/content/en/docs/features.md` under "Routing & load balancing":
  connect-failure failover, 10 s passive exclusion, no retry once the backend received the request, and a
  troubleshooting note (two containers sharing one `VIRTUAL_HOST`, for example via a shared `env_file`; look for
  the failover warning in the logs). Verify the wording against the implemented constants (policy name, 10 s) and
  that `hugo` builds the site if available locally.
- [ ] 3.4 Run `dotnet build DockYarp.slnx` (0 warnings), `dotnet test DockYarp.slnx`, and
  `npx @fission-ai/openspec@latest validate fix-dead-destination-failover --strict`. Verify all three are green and
  that the AOT/trim warning count did not increase (see `docs/aot-readiness.md`).

## Workflow follow-up

- Implementation commit (user), then `/opsx:archive fix-dead-destination-failover` as its own commit.
- Close the loop: remove `openspec/backlog/items/fix-dead-destination-failover.md` and flip the "Upstream failover"
  row in `openspec/backlog/parity.md` to ✅.
- Separate follow-up item to create: YARP's `Proxying to …` log writes full query strings at `Information`, so
  API keys passed in the query leak into the logs.
