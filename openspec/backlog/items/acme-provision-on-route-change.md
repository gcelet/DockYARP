---
id: acme-provision-on-route-change
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: high
nginx-proxy: acme-companion — `docker-gen -watch -notify signal_le_service` (app/start.sh) issues on every container change; `CERTS_UPDATE_INTERVAL` sleep is only the renewal fallback
provenance: 2026-12-09 first deployment on a real server — a new LETSENCRYPT_HOST container got routed but never got a certificate
status: backlog
---

## Why
Routes follow Docker events live, but certificates do not. A new container with `LETSENCRYPT_HOST` (or the
matching label) gets its route right away, then waits up to `Tls:CheckInterval` (12 h by default) for a
certificate. acme-companion issues on every container change, so this is a parity gap.

A related startup problem: the first reconcile pass runs before Docker discovery has populated the route store. So
even containers that already exist at startup wait for the next timer tick.

## Current state
- `src/DockYarp.Tls/CertificateProvisioningService.cs` `ExecuteAsync`: one `ReconcileAsync` right away, then one
  per `PeriodicTimer(options.CheckInterval)` tick. It does not subscribe to route changes.
- `IRouteConfigStore` already exposes `event EventHandler? Changed` (`src/DockYarp.Core/Interfaces/IRouteConfigStore.cs`).
- The startup pass reads `store.Current` before the first discovery snapshot is applied, so it sees no hosts.
- Workaround in use on the deployed server: `Tls:CheckInterval` lowered to 5 min. This is harmless because
  `NeedsCertificate` skips certificates that are still valid.

## Proposed change (sketch)
- Subscribe to `IRouteConfigStore.Changed` and signal a reconcile instead of running it inside the event handler.
  For example, a bounded `Channel<bool>` (capacity 1, `DropWrite`) or a `SemaphoreSlim`-style "dirty" flag that the
  background loop awaits together with the timer tick.
- **Debounce** bursts (compose up of N containers → one pass), mirroring docker-gen's `-wait`. Use a short default
  delay (a few seconds), configurable if useful.
- **Never overlap passes**: one loop runs at a time, and a change that arrives during a pass triggers exactly one
  follow-up pass.
- Keep the timer for renewals; `CheckInterval` stays as the renewal/safety-net cadence.
- Because the first discovery snapshot also fires `Changed`, the event path fixes the startup race too. Keep or
  drop the eager initial pass (it still matters for reserved hosts, e.g. the dedicated admin host, which are not
  route-driven), and decide this in design.
- Unit tests: a store change triggers a pass; a burst of changes coalesces into one pass; a change during a pass
  causes exactly one follow-up pass; a host added after startup is provisioned without waiting for the timer.

## Acceptance criteria (→ scenarios)
- **WHEN** a container declaring `LETSENCRYPT_HOST` appears **THEN** a certificate is requested within the debounce
  delay, not at the next `CheckInterval` tick.
- **WHEN** DockYarp starts with such containers already running **THEN** their certificates are requested once
  discovery has populated the routes, without waiting for the next timer tick.
- **WHEN** several containers appear in a burst **THEN** they are handled by a single coalesced reconcile pass.
- **WHEN** a route change arrives while a pass is running **THEN** passes never overlap and exactly one follow-up
  pass runs.
- **WHEN** no route change happens **THEN** renewals still run on `CheckInterval` as today.

## Notes / risks / references
- Do it after `fix-acme-unknown-challenge-types`; without that fix no certificate is obtained either way.
- Watch ACME rate limits: a flapping container must not cause an order storm. `NeedsCertificate` skips existing
  certificates, but repeated *failures* re-order on every pass. Consider reusing the per-host failure counter for a
  backoff.
- User-facing doc update: the docs site's TLS/ACME section and any mention of the 12 h delay in
  `docs-site/content/en/docs/` / `docs/tls-acme.md`.
- Refs: nginx-proxy `acme-companion/app/start.sh:23`, `acme-companion/app/letsencrypt_service.sh` (`CERTS_UPDATE_INTERVAL` loop).
