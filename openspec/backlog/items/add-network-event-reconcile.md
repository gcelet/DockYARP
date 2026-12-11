---
id: add-network-event-reconcile
capability: docker-discovery
agent: AG-DD
tier: B-runtime
priority: high
status: backlog
nginx-proxy: docker-gen `-event-filter event=connect -event-filter event=disconnect` (nginx-proxy Procfile)
provenance: 2026-12-11 parity pass (docker-gen invocation re-read)
---

## Why
nginx-proxy reconfigures when a container is connected to or disconnected from a network
(`docker network connect proxy app`). DockYarp only listens to container events, so a backend attached to the
proxy network after it started stays unreachable (or a detached one stays routed) until an unrelated event or a
reconnect forces a reconcile.

## nginx-proxy behavior
docker-gen runs with `-watch -wait 100ms:500ms -event-filter event=connect -event-filter event=disconnect`: network
attach/detach events trigger a regeneration like container start/stop.

## DockYarp today
`DockerContainerSource.TryMapEvent` (`src/DockYarp.Docker/Discovery/DockerContainerSource.cs`) drops every message
whose `Type` is not `container`; spec `docker-discovery` "Docker events subscription" lists only `start`, `stop`,
`die`, `update`.

## Proposed change (sketch)
Handle `network` events with action `connect`/`disconnect`: map them to a reconcile of the container named in the
event attributes (`container` attribute), going through the existing debounce. Also covers the proxy container
itself being attached to a new network (re-run `Docker:ProxyNetworks` self-detection).

## Acceptance criteria (→ scenarios)
- **WHEN** a running labeled container is connected to a network the proxy can reach **THEN** its route gets a
  reachable endpoint without restarting anything.
- **WHEN** it is disconnected from that network **THEN** the endpoint on that network is removed.
- **WHEN** the proxy container is connected to a new network **THEN** backends on that network become reachable.

## Notes / risks / references
- Verify the Docker event payload (`Type=network`, `Actor.Attributes.container`) against the client library.
- E2E candidate: fold into the existing `MultiNetworkTests` scenario rather than a new e2e.
