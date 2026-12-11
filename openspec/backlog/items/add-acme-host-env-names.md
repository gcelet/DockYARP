---
id: add-acme-host-env-names
capability: docker-discovery
agent: AG-DD
tier: A-structural
priority: high
status: backlog
nginx-proxy: acme-companion ACME_HOST / ACME_EMAIL (canonical; LETSENCRYPT_HOST / LETSENCRYPT_EMAIL are legacy)
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
acme-companion renamed its per-container variables: `ACME_HOST` and `ACME_EMAIL` are now canonical and
`LETSENCRYPT_HOST`/`LETSENCRYPT_EMAIL` are documented as legacy. A user following today's acme-companion docs sets
`ACME_HOST` on DockYarp and silently gets no certificate.

## nginx-proxy behavior
- `ACME_HOST` preferred, `LETSENCRYPT_HOST` fallback (`coalesce $container.Env.ACME_HOST $container.Env.LETSENCRYPT_HOST`);
  same for `ACME_EMAIL`/`LETSENCRYPT_EMAIL`.
- Other legacy pairs: `ACME_KEYSIZE`/`LETSENCRYPT_KEYSIZE`, `ACME_RESTART_CONTAINER`/`LETSENCRYPT_RESTART_CONTAINER`,
  `ACME_SINGLE_DOMAIN_CERTS`/`LETSENCRYPT_SINGLE_DOMAIN_CERTS` (only relevant once those features exist).

## DockYarp today
`DockerLabels` (`src/DockYarp.Docker/Labels/DockerLabels.cs`) knows only `LETSENCRYPT_HOST` and `LETSENCRYPT_EMAIL`.

## Proposed change (sketch)
Accept `ACME_HOST`/`ACME_EMAIL` in `LabelParser`, `ACME_*` winning over `LETSENCRYPT_*` when both are set (same
env-over-label precedence as today). Keep `LETSENCRYPT_*` fully supported (no deprecation warning: DockYarp users
coming from older setups rely on it).

## Acceptance criteria (→ scenarios)
- **WHEN** a container sets only `ACME_HOST=a.com` **THEN** it is treated exactly like `LETSENCRYPT_HOST=a.com`.
- **WHEN** both `ACME_HOST` and `LETSENCRYPT_HOST` are set **THEN** `ACME_HOST` is used.
- **WHEN** only `ACME_EMAIL` is set **THEN** it is the contact address of the certificate's ACME account.

## Notes / risks / references
- Update `docs/labels-reference.md`, the docs site configuration page and the nginx-proxy migration guide.
- Coordinate with `fix-letsencrypt-host-multi-domain` (same parsing path).
