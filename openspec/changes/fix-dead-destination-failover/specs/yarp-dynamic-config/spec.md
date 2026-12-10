# Spec Delta

## MODIFIED Requirements

### Requirement: Backend health checks
The system SHALL support YARP active and passive health checks per cluster so unhealthy endpoints are not
selected. Passive health SHALL be on for every cluster, whatever its source: a destination whose connection
cannot be established SHALL be excluded from selection for 10 seconds, then become selectable again. When every
destination of a cluster is excluded, the system SHALL keep routing to all of them rather than refuse the request.

#### Scenario: Unhealthy endpoint is excluded
- **WHEN** an endpoint fails its health check
- **THEN** the load balancer stops routing new requests to that endpoint until it recovers

#### Scenario: Destination refusing connections leaves rotation
- **WHEN** a Docker-discovered cluster has two destinations and a request to one of them fails because the connection is refused
- **THEN** new requests to that cluster go only to the other destination for the next 10 seconds

#### Scenario: Excluded destination is retried after the reactivation period
- **WHEN** a destination was excluded after a connection failure and 10 seconds have elapsed
- **THEN** it is selectable again, and receives traffic again if it now accepts connections

#### Scenario: All destinations excluded
- **WHEN** every destination of a cluster has been excluded after connection failures
- **THEN** requests are still forwarded to the cluster's destinations instead of being rejected with `503`

#### Scenario: Backend error responses do not exclude a destination
- **WHEN** a destination accepts the connection and answers with a `5xx` status
- **THEN** the response is returned to the client and the destination stays selectable

## ADDED Requirements

### Requirement: Connect-failure failover
When a request cannot be forwarded because the connection to the selected destination could not be established,
the system SHALL forward the same request to another selectable destination of the cluster, trying each
destination at most once. A failure that happens after the request started being sent to a backend SHALL NOT be
retried. When no destination accepts the connection, the client SHALL receive `502 Bad Gateway`.

#### Scenario: Request served despite a dead destination
- **WHEN** a cluster has one destination that refuses connections and one that accepts them, and a request is routed to the refusing one
- **THEN** the request is forwarded to the other destination and the client receives that destination's response, not `502`

#### Scenario: Request with a body is failed over intact
- **WHEN** a `POST` with a request body is routed to a destination that refuses the connection and another destination accepts connections
- **THEN** the other destination receives the complete, unmodified body

#### Scenario: No destination accepts the connection
- **WHEN** every destination of a cluster refuses connections
- **THEN** the client receives `502 Bad Gateway` after each destination was tried once

#### Scenario: Failure after sending is not retried
- **WHEN** a destination accepts the connection and the request, then fails before or while responding
- **THEN** the request is not forwarded to another destination and the error is returned to the client

#### Scenario: Single-destination cluster
- **WHEN** a cluster's only destination refuses the connection
- **THEN** the client receives `502 Bad Gateway` without any retry
