# Proposal

## Why

When a backend shares several Docker networks with the proxy, DockYarp uses the first one by name. If the application
does not listen on that network, or a firewall blocks it, every request fails with `502`, and nothing in the log says
that another network was available. nginx-proxy makes the same choice, but lists the other candidates in its generated
configuration.

The only setting that decides, `Docker:PreferredNetwork`, applies to every container at once.

## What Changes

- **New container setting `DOCKYARP_NETWORK`** (label or environment variable): the Docker network whose address
  receives this container's traffic. It wins over `Docker:PreferredNetwork`.
- **A warning when it cannot be used**: it names the networks that could be, and the normal selection applies.
- **A warning when the choice is a guess**: several networks fit and no setting decides. It names them, the one
  picked, and the two settings.
- Each warning is logged once per container, not at every Docker event, and only for containers that declare a host.
- Docs: the new setting, and the warnings.

The network picked without a setting does not change.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `docker-discovery`: `Network address selection` accepts the container's own choice; new requirements for that
  choice and for the ambiguity warning.

## Impact

- **Code**: `DockYarp.Docker` only (`NetworkAddressSelector`, `DockerContainerSource`, `ContainerInfo`,
  `DiscoveryReconciler`, `DiscoveryLog`, `DockerLabels`).
- **Tests**: `DockYarp.Docker.Tests`.
- **Behavior**: existing setups with several shared networks get one new warning per container at startup.
