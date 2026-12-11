# Design

## Context

`tecnativa/docker-socket-proxy` is haproxy in front of `/var/run/docker.sock`, mounted as a single file. Docker
resolves a file bind mount once, at container start, so it follows the inode, not the path. When the package
manager upgrades `docker-ce`, the `docker.socket` unit is stopped and started again, which recreates the socket
file with a new inode. A plain `systemctl restart docker` does not recreate it, because `docker.socket` owns the
file. With `live-restore` (or any container that outlives the dockerd restart) the proxy keeps the old, dead inode,
and every request it forwards fails with `503 SC--`. DockYarp retries with backoff (`Docker:MaxReconnectDelay`,
30 s), keeps its last routing snapshot, and runs a full reconcile once it reconnects
(`DockerDiscoveryService`). Nothing breaks visibly. The only traces are a repeated Warning log and, when the admin
API is enabled, `GET /api/health` reporting `Degraded` / `discovery: disconnected`.

## Goals / Non-Goals

**Goals:** every copy-pasteable proxy example recovers on its own; an operator who hits the symptom finds the cause,
the diagnosis and the fix on the deployment page; the alternatives are listed honestly.

**Non-goals:** changing DockYarp's code or log levels (tracked as `add-discovery-failure-alerting`); changing the
e2e AppHost; prescribing a dockerd configuration.

## Decisions

### D1 — Self-healing healthcheck with `kill 1`, inline in every example

```yaml
healthcheck:
  test: ["CMD-SHELL", "wget -q -O /dev/null http://127.0.0.1:2375/_ping || kill 1"]
  interval: 30s
  timeout: 5s
  retries: 3
  start_period: 10s
```

Docker never restarts a container only because it is `unhealthy`. So the probe itself ends PID 1
(`haproxy -W -db`), and the restart policy starts the container again; Docker sets up bind mounts on every start, so it mounts the current socket.
Checked on the tecnativa image: `wget` and `sh` are present, PID 1 is haproxy, and `/_ping` is always allowed and
returns `OK`. This holds with only `CONTAINERS=1` set. `kill 1` sends SIGTERM, which haproxy handles as a clean
stop; Docker counts that as a non-manual exit, so `unless-stopped`/`always` restart it. The probe fails on the
first broken `/_ping`, so `retries` and `interval` add no delay; the check fires within one `interval`. Worst case
is therefore about one interval plus DockYarp's reconnect backoff (≤ 30 s), roughly 1 minute.

The block is repeated **inline** in each example rather than referenced, because the examples are meant to be
copied verbatim (`Copy-paste deployment examples work as written`). Examples that showed no `restart:` on the
proxy gain `restart: unless-stopped`, which is required for the healthcheck to do anything.

*Alternative rejected:* Docker's `--restart on-failure` combined with an `autoheal` sidecar. That adds a container
that needs the full Docker socket, which defeats the purpose of the proxy.

### D2 — One explanatory section plus a troubleshooting entry, both on the deployment page

The deployment page already presents the proxy stack. A new `## Socket proxy: recovering from a recreated Docker
socket` section explains the trap, the healthcheck and the alternatives. A new `## Troubleshooting` section starts
with `### Discovery stopped but traffic still flows`. The other pages' examples carry the healthcheck and one
sentence linking to the deployment section. No new page: a separate Troubleshooting page with a single entry would
be thin, and the section can be split out later when more entries exist.

### D3 — Alternatives as a short table-free list, not recommendations

Each alternative gets one line with its benefit and its cost: systemd drop-in (`ExecStartPost=` restarting the
proxy), apt hook (`DPkg::Post-Invoke`), a dedicated socket directory mounted as a directory (dockerd
`-H unix:///run/docker-proxy/docker.sock` via a drop-in, no stale file mount but host daemon config to own), and a
direct socket mount (same exposure plus the security cost). The healthcheck stays the documented default because
it lives in the compose file, works on any distribution and needs no host change.

### D4 — group-add alternative: document the exposure, don't fake a fix

The direct-socket example has the same stale-mount exposure, and DockYarp's chiseled image has no shell or `wget`
to run a probe. The example file and `docs/deployment.md` say so and point to the socket-proxy default and the
host-level alternatives. A real in-image probe is part of `add-discovery-failure-alerting`.

## Risks / Trade-offs

- [The probe depends on the proxy image's contents (`sh`, `wget`, haproxy as PID 1)] → the reference
  `docker-compose.yml` pins the image digest, and Renovate bumps it with a full E2E run. A future image without
  `wget` would leave the probe always failing, so the proxy would restart in a loop, which is visible rather than
  silent. The deployment section states the assumption.
- [A transient `/_ping` failure, such as dockerd restarting during an upgrade, restarts the proxy once] → harmless:
  the restart takes a few seconds, and DockYarp reconnects and reconciles.
- [Users who already deployed the old example are not fixed by a doc change] → the troubleshooting entry gives the
  immediate fix and the diagnosis, and the release notes carry the change.
