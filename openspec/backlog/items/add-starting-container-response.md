---
id: add-starting-container-response
capability: docker-discovery
agent: AG-DD
tier: B-runtime
priority: high
status: proposed
nginx-proxy: containers are routed whatever their health status (nginx.tmpl has no health condition, checked 2026-12-29)
provenance: 2026-12-29, field feedback from an nginx-proxy migration
---

## Why
While a container's health is `starting`, its host answers `404`, exactly like a host that does not exist. With a
slow health check (long `interval`/`start_period`) this lasts minutes, and the operator looks for a configuration
error. The same container is served immediately behind nginx-proxy.

## DockYarp today
- `ContainerMapper.Map` (`src/DockYarp.Docker/Mapping/ContainerMapper.cs`) skips `Unhealthy` and `Starting`
  containers and only adds a warning. With no other container for the host, no route exists at all, so the request
  gets the default response (`Routing:DefaultResponseStatusCode`, 404).
- Spec `docker-discovery`, "Health-aware endpoint selection", requires the exclusion.

## Proposed change (sketch)
- Keep the host known when all its containers are excluded, and answer `503` with `Retry-After` instead of the
  default response.
- Opt-in setting: route to a `starting` container when the host has no healthy one. `unhealthy` stays excluded.
- To settle in design: `Retry-After` value, precedence over a default host, effect on ACME provisioning and on the
  HTTP→HTTPS redirect, and what the admin API shows for such a host.

## Acceptance criteria (→ scenarios)
- **WHEN** every container of a host is `starting` or `unhealthy` **THEN** a request gets `503` with `Retry-After`.
- **WHEN** a host is declared by no container **THEN** the default response is unchanged.
- **WHEN** the opt-in is set and a host's only container is `starting` **THEN** the request is forwarded to it.
- **WHEN** a healthy sibling exists **THEN** only the healthy one receives traffic, whatever the setting.
