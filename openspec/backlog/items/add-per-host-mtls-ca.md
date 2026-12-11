---
id: add-per-host-mtls-ca
capability: security
agent: AG-SEC
tier: A-structural
priority: medium
status: backlog
nginx-proxy: /etc/nginx/certs/<VIRTUAL_HOST>.ca.crt + <VIRTUAL_HOST>.crl.pem (per-vhost CA / CRL)
provenance: 2026-12-11 parity pass (nginx-proxy "Configuration by files" table)
---

## Why
nginx-proxy lets each vhost trust its own client CA (and CRL) for mTLS, falling back to the global `ca.crt` /
`ca.crl.pem`. DockYarp has a single global client CA and CRL, so two applications with different client PKIs
cannot both use mTLS behind one proxy.

## nginx-proxy behavior
- `<VIRTUAL_HOST>.ca.crt` (per-vhost CA) wins over the global `ca.crt`; same for `<VIRTUAL_HOST>.crl.pem` vs
  `ca.crl.pem`. Enforcement mode via the `ssl_verify_client` label.

## DockYarp today
`Tls:ClientCaCertificatePath` and `Tls:ClientCrlPath` are global (`src/DockYarp.Tls/TlsOptions.cs`); the
per-host part is only the requirement level (`DOCKYARP_CLIENT_CERT`).

## Proposed change (sketch)
Look up `{host}.ca.crt` / `{host}.crl.pem` in the certificate directory (same naming as nginx-proxy), falling back to
the global settings; select them in the per-connection TLS session assembly that already resolves per-host options.
Hot-reload like the other certificate files.

## Acceptance criteria (→ scenarios)
- **WHEN** `a.com.ca.crt` exists and `a.com` requires a client certificate **THEN** only certificates chaining to that
  CA are accepted for `a.com`, while other hosts keep the global CA.
- **WHEN** `a.com.crl.pem` lists a certificate **THEN** it is rejected for `a.com`.
- **WHEN** no per-host file exists **THEN** the global CA/CRL apply (unchanged).

## Notes / risks / references
- The TLS handshake e2e (step-ca) can be extended with a second CA.
