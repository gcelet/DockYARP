## Context

See `proposal.md` - Why. `CertificateProvisioningService` (`src/DockYarp.Tls/CertificateProvisioningService.cs`) is a
`BackgroundService`: `ExecuteAsync` runs `ReconcileAsync` once, then once per `PeriodicTimer(options.CheckInterval)`
tick. `ReconcileAsync` is public and unit-tested directly; it provisions in parallel (max 8) every desired host whose
certificate is missing or near expiry, and tracks consecutive failures per host for log severity only.

`IRouteConfigStore.Changed` is raised after a new snapshot becomes current, never for a no-op `Apply`. Docker
discovery already coalesces bursts of Docker events (`Docker:ReconcileDebounceMin/Max`, 250 ms–2 s), so `Changed`
fires at most a few times per burst — but a `docker compose up` of many services can still span several discovery
passes, and a crash-looping container elsewhere fires it repeatedly.

## Goals / Non-Goals

**Goals:**
- Provision new TLS hosts within seconds of their route appearing, including at startup.
- Never run two passes at once; never lose a change that arrives during a pass.
- Keep a failing host from turning every route change into a new ACME order.

**Non-Goals:**
- Provisioning only the hosts that changed — a full pass is cheap (`NeedsCertificate` is a store lookup per host)
  and keeps one code path.
- Revoking or deleting certificates of hosts whose routes disappear (unchanged; acme-companion does not either).
- Making the backoff schedule configurable — fixed values sized to Let's Encrypt's limits; a key can come later if a
  real need appears.

## Decisions

**Signal with a bounded channel.** A `Channel<bool>` with capacity 1 and `BoundedChannelFullMode.DropWrite`: the
`Changed` handler does `TryWrite(true)` (non-blocking, allocation-free, safe from any thread). A full channel already
means "a pass is pending", so extra writes are dropped — this is the coalescing.

**Loop.** `ExecuteAsync` subscribes to `Changed` *before* the eager startup pass (so a snapshot published during it
is not missed), unsubscribes in `finally`. The loop keeps two pending tasks — the timer tick
(`PeriodicTimer.WaitForNextTickAsync`, only one outstanding call allowed, so the task is kept until it completes) and
`signals.Reader.WaitToReadAsync` — and awaits `Task.WhenAny`. On a signal: wait `ProvisioningDebounce`
(`Task.Delay` with the `TimeProvider`), then drain the channel (`TryRead`), then reconcile. On a tick: drain too (the
pass covers any pending change), then reconcile. Because the drain happens *before* the pass, a change raised during
the pass refills the channel and yields exactly one follow-up pass.

Fixed quiet window after the first signal, not a sliding one: discovery already debounces Docker events, and a
sliding window could postpone provisioning indefinitely under a crash-looping container.

**Backoff state replaces the failure counter.** `ConcurrentDictionary<string, int> consecutiveFailures` becomes
`ConcurrentDictionary<string, FailureState>` with `readonly record struct FailureState(int Count, DateTimeOffset
RetryAt)`. On failure: `Count + 1`, `RetryAt = now + min(1 min × 2^(Count−1), 1 h)`. Before ordering, a host in
backoff (`now < RetryAt`) is skipped with a Debug log. On success: entry removed. The existing Warning/Error severity
logic keeps reading `Count`. The skip check sits after `NeedsCertificate`, so a host with a valid certificate is never
affected.

**Time via `TimeProvider`.** Injected into the service (`TryAddSingleton(TimeProvider.System)`, the same pattern as
`DockerDiscoveryService`). Used for the backoff clock, the debounce delay and the `PeriodicTimer`. Backoff unit tests
use a small hand-written `TimeProvider` subclass overriding `GetUtcNow()` (no new test package). Loop tests use the
real clock with a tiny debounce and poll for the expected state, like `DockerDiscoveryServiceTests`.

## Risks / Trade-offs

- **[Risk]** A flapping environment still triggers a pass per debounce window. → A pass with nothing to do only does
  store lookups; ACME traffic is bounded by `NeedsCertificate` and the backoff.
- **[Risk]** The backoff delays recovery after the operator fixes the cause (DNS, firewall). → Capped at 1 h; a
  restart clears the in-memory state.
- **[Trade-off]** Backoff state is in memory only: a restart retries failing hosts at once. Acceptable — restarts are
  rare and that is today's behavior.
- **[Risk]** Timing-based loop tests could be flaky. → Generous polling timeouts, assertions on "at least / exactly
  after quiescence" rather than precise timings.
