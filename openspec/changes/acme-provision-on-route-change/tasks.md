## 1. Options & wiring (AG-AT)

- [x] 1.1 `TlsOptions.ProvisioningDebounce` (`TimeSpan`, default 5 s) with XML doc; `CheckInterval` doc now says it
  is the renewal / safety-net cadence.
- [x] 1.2 `TlsServiceCollectionExtensions`: `services.TryAddSingleton(TimeProvider.System)`.

## 2. Event-driven loop (AG-AT)

- [x] 2.1 `CertificateProvisioningService`: injects `TimeProvider`; capacity-1 `DropWrite` signal channel; `Changed`
  handler does `TryWrite`.
- [x] 2.2 `ExecuteAsync` subscribes before the startup pass and unsubscribes in `finally`; `RunLoopAsync` awaits
  `WhenAny` over the kept timer-tick task and `WaitToReadAsync`, debounces on a signal, drains before each pass.
  The pending-task creation lives in two small helpers (`NextTick` / `NextSignal`): reassigning
  `.AsTask()` results inline tripped Sonar S5034 (it mis-tracks the `ValueTask` across loop iterations).
- [x] 2.3 Class `<remarks>` updated (startup, route changes, timer, no overlap, backoff).

## 3. Failure backoff (AG-AT)

- [x] 3.1 Failure counter replaced by `FailureState(Count, RetryAt)` (`StructLayout(Auto)`, Meziantou MA0008);
  `internal static Backoff(int)` = 1 min × 2^(n−1), exponent clamped, capped at 1 h; hosts in backoff skipped after
  `NeedsCertificate` with new Debug log `TlsLog.ProvisioningBackedOff` (EventId 6); Warning/Error severity still on
  `Count`; entry removed on success.

## 4. Tests (AG-AT)

- [x] 4.1 Backoff: `FailedHostIsNotRetriedWithinTheBackoff` (manual clock: +30 s skipped, +61 s retried) and
  `BackoffDoublesAndIsCapped` (6 cases incl. 1000 failures → 60 min). The 3 existing failure-log tests advance the
  manual clock by 1 h between passes. Test factory now takes an `Extras(Logger, Clock)` record (AV1561, 5-parameter
  limit).
- [x] 4.2 Loop (`StartAsync`, real clock, 50–300 ms debounce, 1 h `CheckInterval` so the timer never ticks):
  `RouteAddedAfterStartupIsProvisionedWithoutWaitingForTheTimer`, `BurstOfRouteChangesIsCoalescedIntoOnePass`
  (5 changes → 1 pass), `ChangesDuringAPassCauseExactlyOneFollowUpPass` (gated ACME client: no second pass while
  blocked, exactly one after release). Passes counted through a `CountingRouteConfigStore` (one `Current` read per
  pass). Ran the provisioning test class 10× in a row: 10/10 green.

## 5. Docs (AG-AT)

- [x] 5.1 `docs-site/content/en/docs/configuration.md` (`ProvisioningDebounce` row, `CheckInterval` wording),
  `features.md` (automatic certificates bullet), `docs/tls-acme.md` ("When provisioning runs" paragraph),
  `docs/deployment.md` (Tls key list).
- [x] 5.2 Grepped `docs-site/`, `docs/`, `README.md` for the 12 h wording: only the `CheckInterval` default rows
  remain, still accurate.

## 6. Verification

- [x] 6.1 `dotnet build DockYarp.slnx`: 0 errors. `dotnet test --filter "TestCategory!=EndToEnd"`:
  41+151+51+126+161 = 530 tests, 0 failures (`DockYarp.Tls.Tests` +10).
- [x] 6.2 `./build.ps1 E2E`: 43/43 green (image rebuilt in the same run).
- [x] 6.3 `openspec validate acme-provision-on-route-change --strict` passes.
