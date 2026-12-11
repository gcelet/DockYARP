---
id: add-per-container-acme-settings
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: low
status: backlog
nginx-proxy: acme-companion LETSENCRYPT_TEST, ACME_CA_URI, ACME_KEYSIZE, ACME_PREFERRED_CHAIN, ACME_RENEW_AFTER, ACME_RENEW_PRIVATE_KEYS (per container)
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
acme-companion lets each container tune its certificate; DockYarp only has global ACME settings. Mostly useful to
test one host against staging, to serve RSA to legacy clients, or to keep a stable key (DANE/TLSA).

## nginx-proxy behavior
Per container, each overriding the companion's global value:
- `LETSENCRYPT_TEST=true` → Let's Encrypt staging for that container.
- `ACME_CA_URI` (+ `ACME_CA_BUNDLE`) → another CA.
- `ACME_KEYSIZE` → `2048`/`3072`/`4096`/`8192` RSA or `ec-256`/`ec-384`/`ec-521` (global `DEFAULT_KEY_SIZE`, RSA 4096).
- `ACME_PREFERRED_CHAIN` → alternate chain by issuer name.
- `ACME_RENEW_AFTER` → renewal days; `ACME_RENEW_PRIVATE_KEYS=false` → reuse the key on renewal.

## DockYarp today
Global `Tls:AcmeDirectoryUri`; leaf key always ECDSA P-256 (`AcmeClient`); a new key on every renewal; no chain
selection.

## Proposed change (sketch)
Add the global settings first (`Tls:KeyType`, `Tls:PreferredChain`, `Tls:ReuseKeyOnRenewal`), then per-container
labels with the acme-companion names. Per-container CA URI means one ACME account per directory (already keyed by
directory). Split into several changes if it grows.

## Acceptance criteria (→ scenarios)
- **WHEN** a container sets `ACME_KEYSIZE=2048` **THEN** its certificate has an RSA 2048 key.
- **WHEN** a container sets `LETSENCRYPT_TEST=true` **THEN** its certificate is ordered from the staging directory.
- **WHEN** `ACME_RENEW_PRIVATE_KEYS=false` **THEN** renewal keeps the same public key.

## Notes / risks / references
- Depends on `add-acme-host-env-names` for the naming convention; per-container EAB pairs with
  `add-acme-external-account-binding`.
