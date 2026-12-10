# Design

## Context

See `proposal.md` for the incident and the nginx-proxy behavior we match.

- `Program.cs` calls the parameterless `app.MapReverseProxy()`. YARP 2.3's default proxy pipeline is
  `UseSessionAffinity()` → `UseLoadBalancing()` → `UsePassiveHealthChecks()` → forwarder.
- `YarpConfigMapper.BuildHealth` returns `null` unless the core `Cluster.HealthCheck` is set. Neither Docker
  discovery nor the static-config source sets it today, so in practice no cluster has passive health. When it is
  set, passive health uses YARP's `TransportFailureRate`. That policy only judges a destination after at least
  10 requests in a 60 s window and a failure rate of 30 % or more, so it never reacts on a low-traffic home server.
- YARP never retries a request. On a connect failure, `HttpForwarder` sets `502`, records an
  `IForwarderErrorFeature` (`ForwarderError.Request`, inner `HttpRequestException`) and returns. The response has
  not started at that point.
- YARP's default available-destinations policy is `HealthyOrPanic`: if every destination is unhealthy, all of them
  are offered again. That already gives the "all destinations excluded" behavior of the spec.

## Goals / Non-Goals

**Goals:**
- One shared rule decides what a *connect failure* is. Both the failover and the passive health policy use it, so
  they always agree.
- Fail over inside the same request, so the first request that hits a dead destination also succeeds.

**Non-Goals:**
- Retrying after the backend received the request (timeouts, resets, `5xx`). nginx-proxy also skips
  non-idempotent retries by default, and replaying a request a backend may have processed is unsafe.
- Active probing by default (open-source nginx has none). The existing opt-in active config is unchanged.
- New configuration keys or labels. This is parity behavior, always on. It can be added later if a real need
  shows up.
- WebSocket/upgrade requests beyond what falls out naturally. A connect failure on an upgrade is the same
  `ForwarderError.Request` and fails over like any other request.

## Decisions

### D1 — Connect-failure classifier
A static `ConnectFailure.IsConnectFailure(HttpContext)` returns true when the `IForwarderErrorFeature` has
`Error == ForwarderError.Request` and its exception chain contains an `HttpRequestException` whose
`HttpRequestError` is `ConnectionError` or `NameResolutionError`. `HttpRequestError` exists since .NET 8, so no
message parsing is needed.
- *Alternative*: treat any `ForwarderError.Request` as retryable. Rejected: `Request` also covers failures after
  the headers were sent, for example a connection reset while waiting for the response.
- `SecureConnectionError` (backend TLS handshake failure) is left out on purpose. It is a configuration error
  that would hit every request, and excluding the destination would hide it.
- A connect *timeout* is not classified. Measured on .NET 10: `SocketsHttpHandler.ConnectTimeout` against a
  non-routable address surfaces as a bare `TaskCanceledException`, with no `HttpRequestException` and no
  `HttpRequestError`. A destination that silently drops packets therefore still costs the client the connect
  timeout and is not failed over. The docs say so.

### D2 — Failover middleware in an explicit proxy pipeline
`MapReverseProxy()` becomes:
```
MapReverseProxy(p =>
{
    p.UseSessionAffinity();
    p.UseMiddleware<ConnectFailoverMiddleware>();
    p.UseLoadBalancing();
    p.UsePassiveHealthChecks();
});
```
The middleware sits **before** load balancing so it can run "pick + forward" again. On each attempt it:
1. calls `next()`;
2. returns if there is no connect failure (D1), if `Response.HasStarted`, or if the request body was read (D3);
3. adds `ProxiedDestination` to a per-request "tried" set;
4. sets `IReverseProxyFeature.AvailableDestinations` to the cluster's current available destinations
   (`Cluster.DestinationsState.AvailableDestinations`, not the affinity-narrowed list) minus the tried set, and
   stops if that set is empty;
5. clears the error feature (`Features.Set<IForwarderErrorFeature>(null)`), resets `Response.StatusCode` to 200,
   logs a warning (destination, cluster, attempt), and loops.

The loop runs at most once per destination. When no destination is left, the last `502` is what the client gets.
Because `UsePassiveHealthChecks` sits inside the loop, every failed attempt also feeds the passive policy (D4).
- *Alternative*: a `DelegatingHandler` on the forwarder `HttpClient` that rewrites the request URI to another
  destination. Rejected: it bypasses YARP's destination model (no `ProxiedDestination` update, no passive health,
  no affinity), and it would need its own view of the cluster.
- *Alternative*: rely on passive health alone. Rejected: the first request to the dead destination would still
  return `502`, and right after a reactivation the destination is selectable again, so every 10 s a user can hit a
  `502`. In an OIDC flow that is a broken login.

### D3 — Request body safety
Before the first attempt, the middleware wraps `HttpRequest.Body` in a small read-tracking stream (forwarding
stream, counts bytes read). It retries only if no byte was read. A connect failure happens before
`SocketsHttpHandler` serializes the content, so in practice the body is intact. The tracker turns that assumption
into a guaranteed check instead of a hope. The wrapper is installed only when the request can have a body
(`ContentLength > 0` or chunked), so body-less requests (most of them) allocate nothing.
- *Alternative*: buffer the body (`EnableBuffering`). Rejected: it costs memory or disk per request on the hot
  path, for a case that does not need it.

### D4 — Passive policy `ConnectFailure` on every cluster
A custom `IPassiveHealthCheckPolicy` named `DockYarpConnectFailure` marks the destination `Unhealthy` through
`IDestinationHealthUpdater.SetPassive` when D1 matches. The reactivation period is the cluster's
`Passive.ReactivationPeriod`, or 10 s when it is not set. Any other outcome, including a `5xx` response, leaves the
health state alone. That matches nginx's `max_fails=1 fail_timeout=10s` for connect errors.
`YarpConfigMapper.BuildHealth` always returns a `HealthCheckConfig` with
`Passive = { Enabled = true, Policy = "DockYarpConnectFailure", ReactivationPeriod = 10 s }`. `Active` is set only
when the core model asks for it, as today. The available-destinations policy stays at YARP's default
`HealthyOrPanic`.
- *Alternative*: keep `TransportFailureRate` with tuned options (`MinimalTotalCountThreshold = 1`). Rejected: that
  global option would change the meaning for every cluster, and the rate logic still counts non-connect failures
  (timeouts, resets) as reasons to evict.

### D5 — Observability
The middleware logs a `Warning` through a source-generated `LoggerMessage` on each failover:
"Connection to destination {DestinationId} of cluster {ClusterId} failed; retrying on another destination
(attempt {Attempt})". Together with YARP's own warning, this makes the "two containers on one host" mistake visible
in the logs without debug logging.

## Risks / Trade-offs

- [Running the proxy pipeline twice in one request is not a documented YARP pattern] → An integration test covers
  it end to end: real Kestrel destinations, a dead port, a `POST` with a body, the forwarded headers checked on the
  surviving destination. The middleware is the only place that loops, so it is easy to remove if YARP ever breaks
  it.
- [Forwarded-header transforms run once per attempt] → They read the inbound `HttpRequest` (not mutated) and build
  a fresh `HttpRequestMessage` every time. The integration test asserts a single `X-Forwarded-For` hop on the
  surviving destination.
- [Session affinity pinned to a dead destination] → D2 step 4 uses the cluster-level available list, so the request
  fails over, and YARP re-affinitizes to `ProxiedDestination` on the response.
- [A slow connect (no timeout classification) still costs the client the connect timeout] → Out of scope; this
  matches today's behavior.
- [Hiding misconfigurations, as nginx does] → D5's warning keeps the misconfiguration visible. The docs gain a
  troubleshooting note.

## Migration Plan

No configuration changes. Deploy the new image. Rollback means redeploying the previous image. Users who worked
around the issue (by removing `VIRTUAL_HOST` from a sidecar container) do not need to undo anything.
