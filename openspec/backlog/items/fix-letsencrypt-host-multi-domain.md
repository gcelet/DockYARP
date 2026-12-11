---
id: fix-letsencrypt-host-multi-domain
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: high
status: backlog
nginx-proxy: acme-companion ACME_HOST / LETSENCRYPT_HOST (comma-separated, SAN) + ACME_SINGLE_DOMAIN_CERTS
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
The most common nginx-proxy setup lists several domains: `VIRTUAL_HOST=a.com,www.a.com` +
`LETSENCRYPT_HOST=a.com,www.a.com`. DockYarp passes the raw `LETSENCRYPT_HOST` value as **one** ACME identifier
(`"a.com,www.a.com"`), which the CA rejects — no certificate is issued for any of the domains.

## nginx-proxy behavior
- acme-companion splits `ACME_HOST`/`LETSENCRYPT_HOST` on commas, trims spaces and a trailing dot, and by default
  issues **one SAN certificate per container** (first domain = base name), symlinked under each domain's name so
  nginx finds it per `VIRTUAL_HOST`.
- `ACME_SINGLE_DOMAIN_CERTS=true` issues one certificate per domain instead.
- A domain in `LETSENCRYPT_HOST` that is not a `VIRTUAL_HOST` still gets covered (the cert is just unused by nginx).

## DockYarp today
- `ContainerMapper.HostGroup.BuildRoute` (`src/DockYarp.Docker/Mapping/ContainerMapper.cs`) sets
  `CertificateHost = LetsEncryptHost ?? host` with the raw label value, on **every** route of the container.
- `TlsDomains` turns it into one `DesiredCertificate`; `AcmeHttpClient.CreateOrderAsync`
  (`src/DockYarp.Tls/Acme/AcmeHttpClient.cs`) places an order with a single identifier.
- Side effect: with `VIRTUAL_HOST=a.com,b.com` + `LETSENCRYPT_HOST=a.com`, the `b.com` route is marked as
  TLS-enabled with certificate host `a.com`.
- Found by code reading; no test covers a multi-valued `LETSENCRYPT_HOST`.

## Proposed change (sketch)
- Parse `LETSENCRYPT_HOST` as a comma-separated list (trim, drop a trailing dot, ignore empties).
- A route host is TLS-enabled when it appears in that list (or matches a wildcard entry under DNS-01).
- Decide the certificate shape: per-host certificates (current model, simplest with SNI storage `{host}.crt`) vs
  one SAN certificate per container like acme-companion (fewer orders, rate-limit friendly). If SAN, store it once
  and index it under every covered host; offer `ACME_SINGLE_DOMAIN_CERTS` for the per-domain variant.
- Start with a failing unit test reproducing the raw identifier.

## Acceptance criteria (→ scenarios)
- **WHEN** a container declares `VIRTUAL_HOST=a.com,www.a.com` and `LETSENCRYPT_HOST=a.com,www.a.com` **THEN**
  certificates covering both `a.com` and `www.a.com` are requested, and no ACME identifier contains a comma.
- **WHEN** `LETSENCRYPT_HOST` lists only `a.com` while `VIRTUAL_HOST=a.com,b.com` **THEN** only the `a.com` route
  is TLS-enabled; `b.com` is served over HTTP only.
- **WHEN** `LETSENCRYPT_HOST` has spaces or a trailing dot (`"a.com, www.a.com."`) **THEN** they are ignored.

## Notes / risks / references
- Existing stores hold `{host}.crt` per host; a SAN layout change must stay readable by the SNI selector and the
  dashboard/admin certificate inventory.
- Update `docs/labels-reference.md` and the docs site (multi-domain example).
