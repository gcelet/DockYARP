# Spec Delta

## MODIFIED Requirements

### Requirement: Access logging
The system SHALL emit a structured access-log entry (method, host, path, status, elapsed time) for each handled
request, unless access logging is disabled or the request is excluded as defined by the access-log exclusion
rules. The system SHALL support an operator-defined field selection (`AccessLog:Fields`) from a fixed catalog:
when configured, each entry SHALL contain exactly those fields in the configured order; otherwise the default
fields SHALL be emitted unchanged.

#### Scenario: Request is logged
- **WHEN** access logging is enabled and a request is handled
- **THEN** a structured access-log entry with the method, path, response status, and elapsed time is emitted

#### Scenario: Logging can be disabled
- **WHEN** access logging is disabled
- **THEN** no access-log entry is emitted for a handled request

#### Scenario: Infrastructure paths are excluded
- **WHEN** a request is served by DockYarp's own Prometheus scrape endpoint (`/metrics`)
- **THEN** no access-log entry is emitted for it

#### Scenario: Custom field selection is honored
- **WHEN** `AccessLog:Fields` lists a specific set of fields
- **THEN** each access-log entry contains exactly those fields, in the configured order

#### Scenario: Default fields when unconfigured
- **WHEN** no `AccessLog:Fields` is configured
- **THEN** the default access-log fields are emitted unchanged

## ADDED Requirements

### Requirement: Access-log exclusions
Whether a request is logged SHALL depend on what served it, not on its path alone: DockYarp's own Prometheus
scrape endpoint SHALL NOT be logged, and a request proxied to a backend SHALL be logged whatever its path.
`AccessLog:ExcludedPathPrefixes` SHALL default to no prefix, and the prefixes an operator configures SHALL be
the complete exclusion list.

#### Scenario: A backend's /api traffic is logged
- **WHEN** a request for `/api/login` on a backend host is proxied and the backend answers `401`
- **THEN** an access-log entry is emitted for it, with status `401`

#### Scenario: A backend's /metrics path is logged
- **WHEN** `AdminApi:Host` is set and a request for `/metrics` on another host is proxied to a backend
- **THEN** an access-log entry is emitted for it

#### Scenario: Admin API calls are logged
- **WHEN** a request reaches an admin API endpoint, with or without a valid API key
- **THEN** an access-log entry is emitted for it, so rejected API keys are visible

#### Scenario: Configured prefixes are the whole list
- **WHEN** an operator sets `AccessLog__ExcludedPathPrefixes__0=/static`
- **THEN** requests under `/static` are not logged, and requests under `/api` are logged

### Requirement: Access-log client address
The access log's `RemoteIp` field SHALL write an IPv4-mapped IPv6 client address as plain IPv4, and SHALL write
any other address unchanged.

#### Scenario: IPv4 client on a dual-stack listener
- **WHEN** an IPv4 client `203.0.113.7` connects and Kestrel reports `::ffff:203.0.113.7`
- **THEN** the `RemoteIp` field is `203.0.113.7`

#### Scenario: IPv6 client
- **WHEN** an IPv6 client `2001:db8::7` connects
- **THEN** the `RemoteIp` field is `2001:db8::7`
