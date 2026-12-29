---
id: add-per-container-network-selection
capability: docker-discovery
agent: AG-DD
tier: B-runtime
priority: medium
status: proposed
nginx-proxy: first reachable network by name, no per-container choice (nginx.tmpl, checked 2026-12-29)
provenance: 2026-12-29, field feedback from an nginx-proxy migration
---

## Why
When a backend shares several networks with the proxy, DockYarp picks the first by name. If the application does
not listen on that network, or a firewall blocks it, every request fails with `502` and nothing says that another
network was available.

## DockYarp today
- `NetworkAddressSelector.Select` (`src/DockYarp.Docker/Discovery/`) uses `Docker:PreferredNetwork`, then the first
  usable network in ordinal name order. The choice is silent.
- `Docker:PreferredNetwork` is global; there is no per-container setting.

## Proposed change (sketch)
- Warn once per container when several reachable networks exist and none was chosen explicitly: name the candidates,
  the one picked, and the settings that decide.
- Add a per-container key (label or environment variable, name to settle in design) that wins over
  `Docker:PreferredNetwork`; warn when it names a network the container or the proxy is not attached to.

## Acceptance criteria (→ scenarios)
- **WHEN** a container shares two networks with the proxy and no preference applies **THEN** a warning names both
  and the one picked.
- **WHEN** the container names one of them **THEN** its address on that network is used, without warning.
- **WHEN** it names an unusable network **THEN** a warning says so and the normal selection applies.

## Notes / risks / references
- Related: `add-network-event-reconcile` touches the same code; do not merge the two.
