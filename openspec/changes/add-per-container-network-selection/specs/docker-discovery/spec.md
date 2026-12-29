## MODIFIED Requirements

### Requirement: Network address selection
The system SHALL select the container address to forward to from the container's Docker networks: the network the
container itself names when it is usable; otherwise the preferred network when one is configured and the container is
attached to it; otherwise a deterministic choice among the container's networks that SHALL skip the Swarm `ingress`
network. When no network address is available and no reachable set is known, the system SHALL fall back to the
container name.

#### Scenario: Preferred network is used
- **WHEN** a container is attached to `frontend` (10.0.1.2) and `backend` (10.0.2.2) and the preferred network is `backend`
- **THEN** the forwarded address is `10.0.2.2`

#### Scenario: Swarm ingress network is skipped
- **WHEN** a container is attached to `ingress` (10.0.0.5) and `app` (10.0.1.5) and no preferred network is configured
- **THEN** the forwarded address is `10.0.1.5`

#### Scenario: Selection is deterministic
- **WHEN** a container is attached to several networks with no preferred network configured
- **THEN** the same network's IP is chosen on every reconciliation (ordinal by network name)

## ADDED Requirements

### Requirement: Per-container network choice
A container SHALL be able to name, with `DOCKYARP_NETWORK` (label or environment variable), the Docker network whose
address receives its traffic. The choice SHALL win over `Docker:PreferredNetwork`. It is usable when the container has
an address on that network and the proxy shares it, or the proxy's networks are unknown. Otherwise the system SHALL
log a warning naming the usable networks and apply the normal selection.

#### Scenario: Container names one of its networks
- **WHEN** a container shares `a` and `b` with the proxy and sets `DOCKYARP_NETWORK=b`
- **THEN** its address on `b` is used, without a warning

#### Scenario: Container choice wins over the global preference
- **WHEN** `Docker:PreferredNetwork` is `a` and a container on both sets `DOCKYARP_NETWORK=b`
- **THEN** its address on `b` is used

#### Scenario: Named network is not usable
- **WHEN** a container sets `DOCKYARP_NETWORK` to a network that it or the proxy is not attached to
- **THEN** a warning says so and names the usable ones, and the container is routed through the normal selection

### Requirement: Ambiguous network choice is reported
When several networks are usable and neither the container nor `Docker:PreferredNetwork` decides, the system SHALL log
a warning naming them, the one picked, and the settings that decide. A network warning SHALL concern only containers
that declare a host, and SHALL be logged once per container until its content changes.

#### Scenario: Two shared networks and no preference
- **WHEN** a container declaring a host shares `a` and `b` with the proxy and nothing decides
- **THEN** its address on `a` is used and one warning names `a`, `b` and the network picked

#### Scenario: Later reconciliations
- **WHEN** discovery runs again and the container has not changed
- **THEN** the warning is not logged again

#### Scenario: Container that is not proxied
- **WHEN** a container on two shared networks declares no host
- **THEN** no network warning is logged
