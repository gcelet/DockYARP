---
id: add-doc-socket-proxy-stale-mount
capability: documentation
agent: AG-DOC
tier: C-doc
priority: high
status: proposed
nginx-proxy: (internal finding — production incident 2026-12-11, no parity row)
provenance: production incident 2026-12-11 (Docker package upgrade under live-restore froze discovery for ~5 h)
---

## Why
The recommended deployment mounts the Docker socket **as a file** into `tecnativa/docker-socket-proxy`. A file
bind mount is pinned to the inode that existed when the container started. When the host recreates
`/var/run/docker.sock` (new inode) while the proxy container keeps running, the proxy is left talking to a dead
socket. Discovery then stops **silently**: traffic keeps flowing on the routes already in memory, so nothing looks
wrong.

Real incident (2026-12-11): the daemon runs with `"live-restore": true`. An `apt upgrade` of `docker-ce`
(29.10.1 → 29.10.2) restarted dockerd and recreated the socket. Because of live-restore no container restarted,
so the proxy kept its mount on the old inode. For about 5 h, until the proxy was restarted by hand:
- haproxy answered `503 … SC--` to every request;
- DockYarp logged `DockerDiscoveryService: Docker watch ended or failed (attempt N); reconnecting in 00:00:30`
  (first `System.IO.IOException: Invalid chunk header encountered`, then `DockerApiException ServiceUnavailable
  503`), about 600 attempts;
- new containers and label changes were ignored, and ACME issuance never started for a new host.

DockYarp behaved correctly (it kept retrying). The gap is in the documented deployment, which must prevent this.
Note: a plain `systemctl restart docker` does **not** recreate the socket (`docker.socket` owns it); package
upgrades mostly do. So any host that combines live-restore (or containers that otherwise outlive a dockerd
restart) with automatic upgrades is exposed.

## nginx-proxy behavior
N/A — internal finding. nginx-proxy / docker-gen mounting the socket as a file has the same exposure. No
`parity.md` row.

## DockYarp today
- Every compose example that uses the proxy mounts `/var/run/docker.sock:/var/run/docker.sock:ro` with
  `restart: unless-stopped` and **no healthcheck**: `docs-site/content/en/docs/{getting-started,deployment,
  examples,migrating-from-nginx-proxy}.md` (the last one twice), `docs/deployment.md`, and the reference stack
  `docker-compose.yml`.
- `examples/docker-compose.group-add.yml` (the direct-socket alternative) mounts the socket into DockYarp itself.
  It has the same exposure, and the chiseled image has no shell or `wget` for a self-healing healthcheck.
- No troubleshooting page and no mention of live-restore or Docker upgrades anywhere in the docs.
- Signals already in the code: `DiscoveryLog` EventId for `Docker watch ended or failed …` at **Warning**
  (`src/DockYarp.Docker/Discovery/DiscoveryLog.cs`), and `GET /api/health` already reports
  `status: Degraded` / `discovery: disconnected` (`AdminMapper.ResolveHealth`), but only when the admin API is
  enabled (`AdminApi:Surface` is `Disabled` by default).

## Proposed change (sketch)
1. **Explain the trap** (deployment page, with a short troubleshooting entry): a socket mounted as a file, plus a
   recreated socket, leaves the proxy stuck and silently freezes discovery. Also state what still works (existing
   routes) and what does not (new containers, label changes, ACME for new hosts).
2. **Primary fix in every proxy example**: a self-healing healthcheck that kills the proxy's PID 1 when `/_ping`
   fails, so the restart policy recreates the container and it mounts the new socket:
   ```yaml
   healthcheck:
     test: ["CMD-SHELL", "wget -q -O /dev/null http://127.0.0.1:2375/_ping || kill 1"]
     interval: 30s
     timeout: 5s
     retries: 3
     start_period: 10s
   ```
   Checked against the tecnativa image: `wget` is present, PID 1 is `haproxy -W -db`, and `/_ping` is always
   allowed and returns `OK`. State that `restart: unless-stopped` (or `always`) is **required**, and that Docker
   never restarts a container just for being `unhealthy`, which is why the check runs `kill 1`. Bound the
   wait: about `interval × retries`, plus DockYarp's own reconnect backoff (capped by
   `Docker:MaxReconnectDelay`; 30 s in the incident). Verify the key name and default against the options class.
3. **Alternatives**, one line of pros and cons each:
   - systemd drop-in for `docker.service` with `ExecStartPost` that restarts the proxy containers. Host-level and
     covers every dockerd restart, but lives outside compose and is easy to forget on a new host.
   - apt hook `DPkg::Post-Invoke`. Targets the exact trigger (package upgrades), but works only on Debian and
     Ubuntu and also runs on unrelated package operations.
   - A second dockerd socket in a dedicated directory, bind-mounted **as a directory**, so the mount can't go
     stale. Fixes the root cause, but changes the `dockerd`/`docker.socket` configuration.
   - Direct socket mount without a proxy: same problem, and discouraged for security reasons (see the existing
     socket-proxy rationale).
4. **Diagnosis** (troubleshooting):
   - compare `ls -i /var/run/docker.sock` on the host with `docker exec <proxy> ls -i /var/run/docker.sock`.
     Different inodes mean a stale mount;
   - look for the DockYarp log `Docker watch ended or failed` repeating, and `503 … SC--` in the haproxy logs;
   - if the admin API is enabled, `GET /api/health` shows `Degraded` / `discovery: disconnected`;
   - immediate fix: `docker restart <proxy>`.
5. Keep the reference `docker-compose.yml` and `docs/deployment.md` in sync with the site (same healthcheck).

## Acceptance criteria (→ scenarios)
- **WHEN** a reader copies any compose example that uses a socket proxy (docs site, `docs/deployment.md`,
  reference `docker-compose.yml`) **THEN** it includes the self-healing healthcheck or links to it explicitly,
  together with a `restart: unless-stopped`/`always` policy.
- **WHEN** a reader looks for why discovery stopped while traffic still flows **THEN** a deployment or
  troubleshooting section explains the stale socket mount, its cause (socket recreated under live-restore or
  upgrades), the diagnosis (inode comparison, log patterns, `/api/health`), the immediate fix, and the
  alternatives with their trade-offs.
- **WHEN** the docs mention Docker upgrades, live-restore or the group-add alternative **THEN** they are
  consistent with this section. Today nothing covers them, so this adds that coverage, and the group-add example
  notes it has the same exposure and no in-container self-healing.

## Notes / risks / references
- **Follow-up (separate item, not in this doc change): make the failure loud.** The code already has a
  `Degraded` health signal, but nobody sees it by default. Options to evaluate:
  - escalate `Docker watch ended or failed` from Warning to **Error** after N consecutive failures or T minutes;
  - expose an unauthenticated liveness/readiness endpoint, or a Docker `HEALTHCHECK` (hard with a chiseled
    image that has no shell: it would need a built-in probe subcommand) that reports degraded discovery;
  - a metric (`dockyarp_discovery_connected` gauge / consecutive-failure counter) for alerting.
  Tracked as [[add-discovery-failure-alerting]].
- The `kill 1` trick depends on the proxy image (shell, `wget`, PID 1 = haproxy). Pin that assumption to the image
  digest already used in `docker-compose.yml`, and recheck it on Renovate bumps of that image.
- A self-healing restart briefly drops the event stream. DockYarp reconciles on reconnect, so that is harmless.
- The e2e AppHost's `dockerproxy` is out of scope (short-lived, no socket recreation).
