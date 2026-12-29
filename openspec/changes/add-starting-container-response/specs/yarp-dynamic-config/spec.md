## ADDED Requirements

### Requirement: Response of a cluster without endpoints
A request whose route targets a cluster with no endpoint SHALL be answered `503` with a `Retry-After` header of 10
seconds, without contacting a backend. Host matching, HTTPS redirection and access control SHALL apply first, and a
custom error page for `503` SHALL be used when one exists. Such a route SHALL keep its precedence over the default
host, wildcard hosts and shorter paths.

#### Scenario: Known host without a container
- **WHEN** a request targets a host whose cluster has no endpoint
- **THEN** the response is `503` with `Retry-After: 10`

#### Scenario: Unknown host
- **WHEN** a request targets a host that no route matches
- **THEN** the default response is returned, without `Retry-After`

#### Scenario: Default host is configured
- **WHEN** `Routing:DefaultHost` names another host and a request targets a host whose cluster has no endpoint
- **THEN** the response is `503`, not the default host's content

#### Scenario: Protected host
- **WHEN** the host requires Basic Auth and the request carries no credentials
- **THEN** the response is `401`

#### Scenario: Custom error page
- **WHEN** a `503.html` error page is configured
- **THEN** the response carries that page and the `Retry-After` header
