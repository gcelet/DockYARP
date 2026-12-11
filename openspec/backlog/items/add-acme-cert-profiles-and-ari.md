---
id: add-acme-cert-profiles-and-ari
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: medium
status: backlog
nginx-proxy: acme-companion ACME_CERT_PROFILE (global + per container), ACME_RENEW_AFTER
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
Let's Encrypt offers certificate profiles (`classic`, `tlsserver`, `shortlived` ≈ 6 days) and is shortening
certificate lifetimes. DockYarp cannot request a profile, and renews with a fixed `Tls:RenewBeforeExpiry`
(30 days): with a 6-day certificate that margin means "renew on every pass", and a fixed margin is a poor fit for
any lifetime it was not tuned for.

## nginx-proxy behavior
- `ACME_CERT_PROFILE` selects the profile (default: CA default), overridable per container.
- Renewal after `ACME_RENEW_AFTER` days (default 60), overridable per container; the docs tell users to adjust it
  for short profiles.

## DockYarp today
`TlsOptions.RenewBeforeExpiry` (fixed `TimeSpan`, default 30 days) and `CheckInterval` (12 h); no `profile` field in
the `newOrder` request (`src/DockYarp.Tls/Acme/AcmeNewOrderRequest.cs`).

## Proposed change (sketch)
- `Tls:CertificateProfile` (and per-container override later) sent as `profile` in `newOrder` when the directory
  advertises profiles (`meta.profiles`); unknown profile → clear error.
- Renewal margin proportional to the certificate's own lifetime (e.g. renew at 2/3 of validity, as Let's Encrypt
  recommends), with `RenewBeforeExpiry` kept as an optional explicit override.
- Optionally honor ACME Renewal Information (RFC 9773, `renewalInfo` endpoint) when the CA offers it.
- `CheckInterval` default must be short enough for short-lived certificates (acme-companion: 1 h).

## Acceptance criteria (→ scenarios)
- **WHEN** a profile is configured and advertised by the CA **THEN** the order requests it.
- **WHEN** a 6-day certificate is stored **THEN** it is renewed around day 4, not on every pass.
- **WHEN** a 90-day certificate is stored **THEN** it is renewed around day 60 (no regression).
- **WHEN** the CA publishes a renewal window via ARI **THEN** renewal happens inside that window.

## Notes / risks / references
- Pebble supports profiles and ARI, useful for tests.
