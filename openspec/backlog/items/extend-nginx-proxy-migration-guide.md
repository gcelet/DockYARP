---
id: extend-nginx-proxy-migration-guide
capability: documentation
agent: AG-DOC
tier: C-ops
priority: medium
status: backlog
nginx-proxy: (documentation — no parity row)
provenance: 2026-12-29, field feedback from an nginx-proxy migration
---

## Why
The page `docs-site/content/en/docs/migrating-from-nginx-proxy.md` covers compose files, certificates, the ACME
account, private CAs and DNS, but not the behavior differences that break an application after the switch.

## Missing today
- **Upload limit**: 30,000,000 bytes by default, and where to change it.
- **`vhost.d` / `conf.d`**: which DockYarp setting replaces the common directives, and what has no equivalent.
- **Slow health checks**: a `starting` container is not routed, unlike with nginx-proxy.
- **Several networks**: the page says no configuration is needed, which is wrong when a backend shares more than one
  network with the proxy (`Docker:PreferredNetwork`).

## Proposed change (sketch)
Add a "Behavior differences to check" section, each entry giving the symptom, the cause and the setting. Best done
after `add-starting-container-response`, `add-global-max-body-size` and `add-per-container-network-selection`, so
that it describes the final behavior; each of those updates its own entry otherwise.

## Acceptance criteria (→ scenarios)
- **WHEN** an operator reads the migration page **THEN** each of the four differences is listed with its symptom and
  its setting.
