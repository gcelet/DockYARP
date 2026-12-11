## ADDED Requirements

### Requirement: Socket-proxy resilience guidance
Every documented Docker Compose example that runs a Docker socket proxy SHALL give that proxy a self-healing
healthcheck, which ends the proxy's main process when the Docker API `/_ping` fails, together with a
`restart: unless-stopped` (or `always`) policy. The deployment page SHALL explain the stale socket mount, how to
diagnose it, the immediate fix and the alternatives.

#### Scenario: Every socket-proxy example self-heals
- **WHEN** a reader copies any Docker Compose example that runs the socket proxy, from the documentation site,
  `docs/deployment.md` or the reference `docker-compose.yml`
- **THEN** the proxy service carries the `/_ping` healthcheck that kills its PID 1 on failure and a
  `restart: unless-stopped` or `always` policy, and the documentation states that the restart policy is required
  because Docker does not restart a container only because it is unhealthy

#### Scenario: The stale socket mount is explained with its alternatives
- **WHEN** a reader opens the deployment page
- **THEN** it explains that a socket mounted as a file stays bound to the inode present at container start, that
  package upgrades (notably with `live-restore`) can recreate the socket while the proxy keeps running, and that
  discovery then stops silently while existing routes keep serving
- **AND** it lists the alternatives (a systemd drop-in, an apt hook, a dedicated socket directory mounted as a
  directory, a direct socket mount), each with its trade-off

#### Scenario: Frozen discovery can be diagnosed and fixed
- **WHEN** a reader looks up why new containers or label changes are ignored while traffic still flows
- **THEN** a troubleshooting entry shows how to compare the host's and the proxy's socket inodes, the DockYarp log
  pattern `Docker watch ended or failed` and haproxy's `503 … SC--`, the `GET /api/health` discovery status, and
  the immediate fix of restarting the proxy container

#### Scenario: The direct-socket alternative states its exposure
- **WHEN** a reader looks at the group-add (direct socket mount) alternative
- **THEN** it states that the same stale-mount exposure applies and that the DockYarp image cannot self-heal it
  with a healthcheck
