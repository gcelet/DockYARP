---
id: add-dns01-providers
capability: tls-acme
agent: AG-AT
tier: B-runtime
priority: medium
status: backlog
nginx-proxy: acme-companion ACME_CHALLENGE=DNS-01 + ACMESH_DNS_API_CONFIG (acme.sh dnsapi, 150+ providers)
provenance: 2026-12-11 parity pass (first read of acme-companion)
---

## Why
DNS-01 is the only way to get wildcard certificates. acme-companion delegates to acme.sh and covers 150+ DNS
providers; DockYarp only speaks RFC 2136 (Dynamic DNS Update), which most users' DNS hosts (Cloudflare, OVH,
Gandi, Route 53, Hetzner…) do not offer. In practice wildcard issuance is out of reach for most users.

## nginx-proxy behavior
`ACME_CHALLENGE=DNS-01` with `ACMESH_DNS_API_CONFIG` (YAML/JSON: `DNS_API: dns_cf`, credentials, `DNS_SLEEP`
propagation wait), global or per container.

## DockYarp today
`IDnsChallengeProvider` with a single implementation, `Rfc2136DnsChallengeProvider` (`src/DockYarp.Tls/`), configured
by `Tls:DnsUpdate*`. RFC 2136 was chosen on purpose (no third-party account needed).

## Proposed change (sketch)
Keep RFC 2136 and add providers behind `IDnsChallengeProvider`, selected by `Tls:DnsProvider`, starting with the
most requested one (Cloudflare API token). Add a configurable propagation wait / TXT pre-check. Each provider is
hand-written HTTP (no SDK) to stay AOT-friendly. Decide the initial list with the user before proposing.

## Acceptance criteria (→ scenarios)
- **WHEN** `Tls:DnsProvider=cloudflare` with a valid token **THEN** the `_acme-challenge` TXT record is created,
  validated and removed after the challenge.
- **WHEN** no provider is configured and a host requests DNS-01 **THEN** provisioning fails with a clear message.
- **WHEN** RFC 2136 is configured **THEN** behavior is unchanged.

## Notes / risks / references
- Provider credentials are secrets: never logged, documented as env/secret files.
- Live validation needs a real account; unit-test the HTTP calls against a fake.
