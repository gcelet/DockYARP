# Spec Delta

## MODIFIED Requirements

### Requirement: Access logging
The system SHALL emit a structured access-log entry (client address, method, host, path, status, elapsed time)
for each handled request, unless access logging is disabled or the request is excluded as defined by the
access-log exclusion rules. The system SHALL support an operator-defined field selection (`AccessLog:Fields`) from
a fixed catalog: when configured, each entry SHALL contain exactly those fields in the configured order; otherwise
the default fields SHALL be emitted unchanged.

#### Scenario: Request is logged
- **WHEN** access logging is enabled and a request is handled
- **THEN** a structured access-log entry with the client address, method, path, response status, and elapsed time
  is emitted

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

#### Scenario: The default entry carries the client address
- **WHEN** no `AccessLog:Fields` is configured and a client `203.0.113.7` sends a request
- **THEN** the entry starts with `203.0.113.7` and carries it as the structured `RemoteIp` value

## ADDED Requirements

### Requirement: Access-log serving application fields
The access-log field catalog SHALL include the route, the cluster, and the destination address that served a
proxied request (`RouteId`, `ClusterId`, `Destination`). `RouteId` and `ClusterId` SHALL be empty when the request
did not reach a proxy route, and `Destination` SHALL be empty when no destination was selected.

#### Scenario: A proxied request names its application
- **WHEN** `AccessLog:Fields` includes `ClusterId` and `Destination` and a request is proxied
- **THEN** the entry carries the cluster id and the address of the destination the request was sent to

#### Scenario: A request DockYarp answers itself
- **WHEN** `AccessLog:Fields` includes `RouteId`, `ClusterId`, and `Destination` and DockYarp answers the request
  itself (for example a redirect to HTTPS)
- **THEN** those fields are empty

### Requirement: Access-log rendered message for custom fields
When `AccessLog:Fields` is configured, the access-log entry's message SHALL be the rendered `key=value` line, so
a structured formatter (for example the JSON console formatter) shows that line, not a type name.

#### Scenario: JSON formatter shows the rendered message
- **WHEN** `AccessLog:Fields` is set and the console logger uses the JSON formatter
- **THEN** the entry's `Message` is the rendered `key=value` line, `State` carries each selected field, and no
  value anywhere in the entry is a .NET type name

### Requirement: Access-log control-character escaping
Every request-derived value written to the access log SHALL have its control characters (Unicode category `Cc`)
replaced by a `\xNN` escape, in the default entry and in every selectable field, so one request always yields one
log line and cannot inject terminal control sequences.

#### Scenario: An encoded newline in the path is escaped
- **WHEN** a client requests `/a%0Ab` and Kestrel decodes the path to `/a` + LF + `b`
- **THEN** the logged path is `/a\x0Ab` and the entry is a single line

#### Scenario: Other control characters are escaped
- **WHEN** a request-derived value contains a carriage return or an escape character (`%0D`, `%1B`)
- **THEN** they are logged as `\x0D` and `\x1B`

#### Scenario: Ordinary values are unchanged
- **WHEN** a request-derived value contains no control character
- **THEN** it is logged exactly as received
