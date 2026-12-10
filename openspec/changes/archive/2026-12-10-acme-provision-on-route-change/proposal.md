## Why

Routes follow Docker events live, but certificates do not. `CertificateProvisioningService` reconciles once at
startup and then every `Tls:CheckInterval` (12 h by default). A new container declaring `LETSENCRYPT_HOST` is routed at
once but waits up to 12 h for its certificate. The startup pass is also too early: it runs before Docker discovery has
published the first route snapshot, so it sees no hosts and even containers already running at startup wait for the
next tick. acme-companion issues on every container change (`docker-gen -watch -notify`), so this is a parity gap,
found on the first real-server deployment.

## What Changes

- The provisioning service subscribes to `IRouteConfigStore.Changed` and runs a reconcile pass after each route
  change, coalesced by a short debounce window (new key `Tls:ProvisioningDebounce`, default 5 s). The event only
  signals the background loop; no ACME work runs in the event handler.
- Passes never overlap: a change arriving during a pass triggers exactly one follow-up pass.
- The `CheckInterval` timer stays as the renewal and safety-net cadence. The eager startup pass stays too (reserved
  hosts such as the dedicated admin host are not route-driven); the first discovery snapshot then triggers the pass
  that covers already-running containers.
- **Per-host failure backoff**: after a failed provisioning attempt, a host is not retried before a delay that doubles
  with each consecutive failure (1 min, 2 min, 4 min, … capped at 1 h), whatever triggers the pass. Without it, any
  route change anywhere would re-order a failing host and quickly hit the CA's failed-validation rate limit. Success
  resets it, like the existing consecutive-failure counter it extends.

## Capabilities

### New Capabilities
<!-- none -->

### Modified Capabilities
- `tls-acme`: certificate provisioning reacts to route changes (debounced, non-overlapping) instead of only at startup
  and on the timer, and a failing host is retried with a bounded exponential backoff.

## Impact

- `src/DockYarp.Tls/CertificateProvisioningService.cs`: event subscription, signal channel, debounce, loop rework,
  per-host failure state (count + next attempt time); takes a `TimeProvider` (constructor 6 → 7 parameters).
- `src/DockYarp.Tls/TlsOptions.cs`: `ProvisioningDebounce` (default `00:00:05`).
- `src/DockYarp.Tls/TlsServiceCollectionExtensions.cs`: `TryAddSingleton(TimeProvider.System)`.
- `src/DockYarp.Tls/TlsLog.cs`: a Debug log for a host skipped by the backoff.
- Tests: `tests/DockYarp.Tls.Tests/CertificateProvisioningServiceTests.cs`.
- Docs: `docs-site/content/en/docs/configuration.md` (new key, `CheckInterval` wording), `features.md` if it mentions
  the provisioning cadence, `docs/tls-acme.md`, `docs/deployment.md` key list. Parity row "ACME HTTP-01, renewal…"
  loses its gap note.
