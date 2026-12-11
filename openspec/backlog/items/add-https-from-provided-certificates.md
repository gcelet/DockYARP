---
id: add-https-from-provided-certificates
capability: security
agent: AG-SEC
tier: A-structural
priority: high
status: backlog
nginx-proxy: "How SSL Support Works" / "Certificate selection" — HTTPS is enabled by the presence of <VIRTUAL_HOST>.crt/.key
provenance: 2026-12-11 parity pass (matrix row "Provided certs" was over-rated ✅)
---

## Why
In nginx-proxy, mounting `foo.com.crt` + `foo.com.key` (or a parent-domain wildcard cert, or a trusted
`default.crt`) is enough: the vhost gets HTTPS, the HTTP→HTTPS redirect (`HTTPS_METHOD=redirect` by default),
HSTS and its `SSL_POLICY`. In DockYarp the certificate is served via SNI, but without `LETSENCRYPT_HOST` or
`CERT_NAME` the route has no TLS metadata, so there is no redirect, no HSTS, and `HTTPS_METHOD`/`HSTS`/
`SSL_POLICY`/`EXTERNAL_HTTPS_PORT` set on the container are silently ignored.

## nginx-proxy behavior
Certificate selection per vhost: `CERT_NAME` → exact `<host>.crt` → parent domain `<parent>.crt` → trusted
`default.crt` → no HTTPS. When a certificate is selected, the HTTPS server block exists and the per-vhost TLS
settings apply; the default `HTTPS_METHOD` is `redirect`.

## DockYarp today
- `ContainerMapper.HostGroup.BuildRoute` creates `HostTlsMetadata` only when `LETSENCRYPT_HOST` or `CERT_NAME` is set.
- `HttpsRedirectionMiddleware` returns early when `route.Tls` is null (`src/DockYarp.Security/HttpsRedirectionMiddleware.cs`).
- Spec `tls-acme` "Per-host TLS attributes apply to TLS-configured hosts only" encodes this.

## Proposed change (sketch)
Always build the per-host TLS attributes (method, HSTS, policy, ports, missing-cert behavior) from the container,
and decide "HTTPS available" at request time from the certificate inventory (`ICertificateAvailability`) rather
than from the presence of ACME labels. ACME provisioning stays opt-in via `LETSENCRYPT_HOST`/`ACME_HOST`.
Revisit the `trusted default.crt` case explicitly (nginx-proxy enables HTTPS for every vhost then).

## Acceptance criteria (→ scenarios)
- **WHEN** `foo.com.crt`/`.key` is in the certificate directory and a container declares only `VIRTUAL_HOST=foo.com`
  **THEN** an HTTP request to `foo.com` is redirected to HTTPS and the HTTPS response carries HSTS.
- **WHEN** the same host has no matching certificate **THEN** it is served over HTTP with no redirect.
- **WHEN** such a host sets `HTTPS_METHOD=noredirect` or `SSL_POLICY=Mozilla-Modern` **THEN** the setting applies.
- **WHEN** a host has neither ACME label nor certificate **THEN** no ACME order is placed.

## Notes / risks / references
- Behavior change for existing users who mount certs without labels: they gain redirects. Call it out in the
  changelog.
- Modifies a `tls-acme` requirement and the `security` HTTPS enforcement requirement.
