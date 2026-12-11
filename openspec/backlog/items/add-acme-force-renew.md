---
id: add-acme-force-renew
capability: admin-api
agent: AG-AA
tier: A-structural
priority: low
status: backlog
nginx-proxy: acme-companion container utilities `force_renew` and `signal_le_service`
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
After fixing a DNS record, changing CA settings or recovering from a revoked certificate, an operator wants to
renew now rather than wait for the next pass or a restart. acme-companion offers this; DockYarp offers listing
(`/api/certs`) and revocation from the dashboard, but no renewal.

## nginx-proxy behavior
- `docker exec <companion> force_renew` renews every certificate in use, even if not due.
- `docker exec <companion> signal_le_service` runs the service loop now (no forced renewal).
- `cert_status` prints certificate information (DockYarp equivalent: `/api/certs` + dashboard).

## DockYarp today
`CertificateProvisioningService` runs on route changes and every `Tls:CheckInterval`; the admin surface is read-only
except explicit dashboard opt-in actions (convert, re-encrypt, revoke).

## Proposed change (sketch)
A dashboard action "Renew now" per certificate (and "run a provisioning pass"), following the existing opt-in rule
for mutating dashboard actions; it resets the host's failure backoff and forces renewal of that certificate.

## Acceptance criteria (→ scenarios)
- **WHEN** an operator triggers "Renew now" for a host **THEN** a new certificate is ordered and replaces the stored
  one, whatever its expiry.
- **WHEN** a host is in failure backoff and the operator triggers a pass **THEN** the backoff is reset and the host is
  attempted.
- **WHEN** mutating dashboard actions are not enabled **THEN** the action is not exposed.

## Notes / risks / references
- Respect CA rate limits: no "renew all" button without a confirmation.
- Updates the admin-api spec "explicit opt-in exceptions" list.
