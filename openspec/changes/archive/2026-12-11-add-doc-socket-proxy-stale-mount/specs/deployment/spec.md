## MODIFIED Requirements

### Requirement: Reference Compose stack
The system SHALL provide a reference `docker-compose.yml` demonstrating label-based configuration for at
least one sample service reachable through DockYarp by its `VIRTUAL_HOST`. DockYarp SHALL run as a
non-root container and, by default, reach the Docker API through a socket-proxy service rather than mounting
the Docker socket directly. The socket-proxy service SHALL carry a self-healing healthcheck and a restart policy,
so that it recovers on its own when the host recreates the Docker socket.

#### Scenario: Sample service reachable through the proxy
- **WHEN** the reference stack is started and a request is sent to DockYarp with the sample service's `VIRTUAL_HOST`
- **THEN** the request is proxied to the sample service and returns its response

#### Scenario: Discovery works without mounting the socket into DockYarp
- **WHEN** the reference stack is started
- **THEN** DockYarp discovers containers through the socket-proxy endpoint while running as a non-root
  container that does not mount the Docker socket

#### Scenario: The socket proxy recovers from a recreated Docker socket
- **WHEN** the host recreates `/var/run/docker.sock` (for example a Docker package upgrade under `live-restore`)
  while the socket-proxy container keeps running
- **THEN** the proxy's healthcheck fails on `/_ping`, ends the proxy's main process, and the restart policy
  restarts the container on the current socket, after which DockYarp reconnects and resumes discovery
