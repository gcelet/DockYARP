# Proposal

## Why

While a container's Docker health is `starting`, its host answers `404`, exactly like a host that does not exist.
With a slow health check (long `interval` or `start_period`) this lasts minutes, and the operator looks for a
configuration error. nginx-proxy does not look at health at all: it routes to the same container at once.

The cause is that DockYarp forgets the host entirely when all its containers are excluded. Its certificate settings,
redirect and access rules disappear with the route.

## What Changes

- **A host stays known while its containers are `starting` or `unhealthy`.** With no container able to serve it, it
  answers `503` with `Retry-After: 10` instead of the default response. Custom error pages (`503.html`) apply.
- **New key `Docker:RouteStartingContainers`** (default `false`): route to a `starting` container when the host has
  no better one. An `unhealthy` container is never routed to.
- **Certificates are requested without waiting for health**, so HTTPS is ready when the container is.
- The admin API lists such a host with a cluster that has no endpoint, and the dashboard says so in words.
- Docs: health behavior, the new key, and the difference with nginx-proxy in the migration page.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `docker-discovery`: `Health-aware endpoint selection` accepts the opt-in; new requirements for a host without an
  eligible container and for the opt-in itself.
- `yarp-dynamic-config`: new requirement for the response of a cluster without endpoints.
- `admin-api`: new requirement for showing such a cluster.

## Impact

- **Code**: `DockYarp.Docker` (`ContainerMapper`, `DockerDiscoveryOptions`, `DiscoveryReconciler`), `DockYarp.App`
  (one middleware in the proxy pipeline), `DockYarp.Dashboard` (one cell).
- **Tests**: `DockYarp.Docker.Tests`, `DockYarp.IntegrationTests`, and the existing E2E `UnhealthyBackend_IsExcluded`,
  whose expected result changes.
- **Behavior**: a request that used to fall through to something else while its container was excluded now gets the
  `503`: a default host, a wildcard host, or a shorter path of the same host. When the excluded container serves
  the default host itself, unknown hosts get the `503` too.
