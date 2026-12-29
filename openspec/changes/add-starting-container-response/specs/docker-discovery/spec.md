## MODIFIED Requirements

### Requirement: Health-aware endpoint selection
The system SHALL route to a container that is `healthy` or declares no health check. It SHALL NOT route to a
container whose Docker health status is `unhealthy`, nor to one that is `starting` unless routing to starting
containers is enabled. When several containers share a host, an excluded container SHALL NOT remove the healthy
siblings from the cluster, nor change the settings of the host they serve.

#### Scenario: Healthy container is routed
- **WHEN** a container declaring `VIRTUAL_HOST=app.local` reports health `healthy`
- **THEN** its endpoint is added to the `app.local` cluster

#### Scenario: Unhealthy container is excluded
- **WHEN** a container declaring `VIRTUAL_HOST=app.local` reports health `unhealthy`
- **THEN** no endpoint is added for it and the exclusion is reported

#### Scenario: Container without a health check is routed
- **WHEN** a container declaring `VIRTUAL_HOST=app.local` has no health check
- **THEN** its endpoint is added to the `app.local` cluster

#### Scenario: Healthy sibling still serves the host
- **WHEN** two containers share `VIRTUAL_HOST=app.local` and one is `unhealthy` while the other is `healthy`
- **THEN** the `app.local` cluster contains only the healthy container's endpoint

#### Scenario: Settings come from the healthy container
- **WHEN** a `starting` container and a `healthy` one share a host with different labels, in any order
- **THEN** the host's route uses the labels of the healthy container

## ADDED Requirements

### Requirement: Hosts without an eligible container stay known
The system SHALL keep the routes declared by a running container excluded for its health, with their TLS, redirect and
access settings, through a cluster that has no endpoint when no other container serves them. This SHALL apply to
`VIRTUAL_HOST` and `VIRTUAL_HOST_MULTIPORTS`. Certificate provisioning SHALL NOT wait for the container to be healthy.

#### Scenario: Only container is starting
- **WHEN** the only container declaring `VIRTUAL_HOST=app.local` is `starting`
- **THEN** a route exists for `app.local` and its cluster has no endpoint

#### Scenario: Container becomes healthy
- **WHEN** that container then becomes `healthy`
- **THEN** its endpoint is added to the `app.local` cluster without a restart

#### Scenario: Certificate is requested while starting
- **WHEN** the starting container declares `LETSENCRYPT_HOST=app.local`
- **THEN** `app.local` is among the hosts to certify

#### Scenario: Host declared by no container
- **WHEN** no running container declares a host
- **THEN** no route exists for it and the default response is unchanged

### Requirement: Opt-in routing to starting containers
The system SHALL provide `Docker:RouteStartingContainers`, disabled by default. When it is enabled, a cluster that has
no `healthy` container and none without a health check SHALL use its `starting` containers as endpoints. An
`unhealthy` container SHALL NOT be used, whatever the setting.

#### Scenario: Only container is starting
- **WHEN** the setting is enabled and the only container of a host is `starting`
- **THEN** requests for that host are forwarded to it

#### Scenario: Healthy sibling exists
- **WHEN** the setting is enabled and a host has a `healthy` container and a `starting` one
- **THEN** only the healthy container receives traffic

#### Scenario: Only container is unhealthy
- **WHEN** the setting is enabled and the only container of a host is `unhealthy`
- **THEN** the host's cluster has no endpoint
