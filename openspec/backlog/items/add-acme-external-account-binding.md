---
id: add-acme-external-account-binding
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: medium
status: backlog
nginx-proxy: acme-companion ACME_EAB_KID / ACME_EAB_HMAC_KEY / ZEROSSL_API_KEY (global and per container)
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
Several public ACME CAs (ZeroSSL, Google Trust Services, Sectigo, most commercial CAs) require External Account
Binding (RFC 8555 §7.3.4) to create an account. DockYarp can point at any ACME directory but cannot register an
account there.

## nginx-proxy behavior
- `ACME_EAB_KID` + `ACME_EAB_HMAC_KEY` on the companion (default) or per container (override) are passed at
  account registration.
- `ZEROSSL_API_KEY`: the companion calls the ZeroSSL API to obtain EAB credentials itself.

## DockYarp today
The hand-rolled ACME v2 client (`src/DockYarp.Tls/Acme/`) registers accounts with a JWS signed by the account key
only; `TlsOptions` has no EAB settings.

## Proposed change (sketch)
Add `Tls:EabKeyId` + `Tls:EabHmacKey` (secret, base64url) and send the `externalAccountBinding` JWS (HS256 over the
account public JWK) in `newAccount`. Account persistence already keys by directory; EAB only matters at creation.
ZeroSSL API-key bootstrapping is optional (a second step).

## Acceptance criteria (→ scenarios)
- **WHEN** EAB credentials are configured and no account exists for the directory **THEN** `newAccount` carries a
  valid `externalAccountBinding` and the account is created.
- **WHEN** the CA requires EAB (`externalAccountRequired`) and none is configured **THEN** provisioning fails with
  a clear log message naming the missing setting.
- **WHEN** an account already exists **THEN** EAB settings are not needed.

## Notes / risks / references
- Testable against Pebble (supports EAB) or step-ca; keep the HMAC key out of logs.
- Per-container EAB (acme-companion supports it) only makes sense with per-container CA URIs → see
  `add-per-container-acme-settings`.
