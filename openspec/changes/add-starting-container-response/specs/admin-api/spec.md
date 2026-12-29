## ADDED Requirements

### Requirement: Clusters without endpoints are visible
The admin API and the dashboard SHALL list a host whose cluster has no endpoint like any other. `/api/clusters` SHALL
report an empty endpoint list for it, and the dashboard SHALL state in words that no container is available.

#### Scenario: Host whose container is starting
- **WHEN** the only container of a host is `starting` and an operator opens the dashboard
- **THEN** the host is listed and its endpoint cell says that no container is available
