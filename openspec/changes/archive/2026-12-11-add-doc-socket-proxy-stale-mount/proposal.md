# Proposal

## Why

The recommended deployment bind-mounts `/var/run/docker.sock` **as a file** into `tecnativa/docker-socket-proxy`.
A file bind mount is pinned to the inode that existed when the container started. If the host recreates the
socket while the proxy keeps running, the proxy is left talking to a dead socket. DockYarp keeps serving the routes
it has in memory, but discovery freezes **silently**: new containers, label changes and ACME for new hosts are all
ignored.

This happened in production on 2026-12-11. The daemon runs with `"live-restore": true`, and an `apt upgrade` of
`docker-ce` (29.10.1 → 29.10.2) restarted dockerd and recreated the socket. No container restarted, so the proxy
kept the old inode. For about 5 h, haproxy answered `503 … SC--` and DockYarp logged `Docker watch ended or failed`
about 600 times, until the proxy was restarted by hand. DockYarp behaved as designed. The gap is in the documented
deployment. No documentation page mentions this trap, live-restore or Docker upgrades, and no compose example
protects against it.

## What Changes

- **Self-healing proxy in every example.** Every compose example that runs the socket proxy gets a healthcheck that
  probes `/_ping` and kills the proxy's PID 1 on failure, plus a `restart: unless-stopped` policy, so the
  container restarts and mounts the current socket. This covers the docs site (`getting-started`, `deployment`,
  `examples`, `migrating-from-nginx-proxy` ×2), `docs/deployment.md` and the reference `docker-compose.yml`.
- **Deployment page section** on the stale socket mount: the cause (a socket recreated under live-restore or by
  package upgrades), its silent effect, why the healthcheck needs `kill 1` and a restart policy, and the
  alternatives with their trade-offs (systemd `ExecStartPost` drop-in, apt `DPkg::Post-Invoke` hook, a dedicated
  socket directory mounted as a directory, a direct socket mount).
- **Troubleshooting entry** on the deployment page for "discovery stopped but traffic still flows": compare socket
  inodes, look for the log pattern and haproxy's `503 SC--`, check `GET /api/health`, and apply the immediate fix
  `docker compose restart dockerproxy`.
- The **group-add alternative** (`examples/docker-compose.group-add.yml`, `docs/deployment.md`) states that it has
  the same exposure and no in-container self-healing, because the chiseled image has no shell.

No code change. Making the outage visible from DockYarp itself is tracked separately as
`add-discovery-failure-alerting`.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `documentation`: new requirement `Socket-proxy resilience guidance`. Every socket-proxy compose example includes
  the self-healing healthcheck and a restart policy, and the deployment page explains the stale mount, how to
  diagnose it and the alternatives.
- `deployment`: `Reference Compose stack` gains a scenario. The reference stack's socket proxy recovers on its own
  after the host recreates the Docker socket.

## Impact

- Docs: `docs-site/content/en/docs/{getting-started,deployment,examples,migrating-from-nginx-proxy}.md`,
  `docs/deployment.md`.
- Deployment artifacts: `docker-compose.yml`, `examples/docker-compose.group-add.yml` (a comment only).
- No source, test or e2e change. The e2e AppHost's `dockerproxy` is short-lived and never sees a recreated socket.
