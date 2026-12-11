---
title: Deployment
weight: 7
description: Running DockYARP in production.
---

## Docker Compose

DockYARP's runtime image is non-root and cannot open `/var/run/docker.sock` directly — it reaches the Docker API
through a read-only [socket proxy](https://github.com/Tecnativa/docker-socket-proxy):

```yaml
services:
  dockerproxy:
    image: tecnativa/docker-socket-proxy
    environment:
      CONTAINERS: "1"
    volumes:
      - /var/run/docker.sock:/var/run/docker.sock:ro
    healthcheck:   # self-healing, see "Socket proxy: recovering from a recreated Docker socket" below
      test: ["CMD-SHELL", "wget -q -O /dev/null http://127.0.0.1:2375/_ping || kill 1"]
      interval: 30s
      timeout: 5s
      retries: 3
      start_period: 10s
    restart: unless-stopped   # required: the healthcheck relies on it

  dockyarp:
    image: ghcr.io/gcelet/dockyarp   # or dockyarp:local for a local build
    ports:
      - "80:8080"
      - "443:8443"
    environment:
      Docker__Enabled: "true"
      Docker__DockerEndpoint: "tcp://dockerproxy:2375"
    volumes:
      - dockyarp-certs:/certs
    depends_on: [dockerproxy]
    restart: unless-stopped

  web:
    image: my-app
    labels:
      - "VIRTUAL_HOST=app.example.io"
      - "VIRTUAL_PORT=8080"
      - "LETSENCRYPT_HOST=app.example.io"
      - "LETSENCRYPT_EMAIL=admin@example.io"

volumes:
  dockyarp-certs:
```

## Notes

- Only the socket proxy mounts `/var/run/docker.sock`, and read-only (`:ro`); DockYARP itself never touches it.
- Persist the certificate directory (here `/certs`) so ACME certificates survive restarts.
- Publish host ports **80** and **443** onto the container's **8080**/**8443** (its non-root defaults); port 80
  also serves the ACME HTTP-01 challenge and HTTP→HTTPS redirects.
- Scope discovery on busy hosts with `Docker:ContainerFilters` (e.g. only containers carrying a given label).
- The admin API and dashboard are off by default (`AdminApi:Surface: Disabled`) — see
  [Examples](/docs/examples/#dedicated-admin-host-with-its-own-https-certificate) to turn them on behind a
  dedicated host.

> Reachability, host-network backends, and multi-network setups are covered under
> [Configuration](/docs/configuration/) (`Docker:ProxyNetworks`, `Docker:HostAddress`).

## Socket proxy: recovering from a recreated Docker socket

The socket proxy mounts `/var/run/docker.sock` as a **file**. Docker resolves a file bind mount once, when the
container starts, so the mount follows that file's inode, not its path. If the host later **recreates** the socket
while the proxy keeps running, the proxy is left on the old, dead socket:

- this typically happens on a **Docker package upgrade** (`apt upgrade docker-ce`, unattended upgrades), which
  recreates the socket. With `"live-restore": true` in `daemon.json`, or any setup where containers outlive the
  daemon restart, the proxy does not restart and keeps the old socket. A plain `systemctl restart docker` does not
  recreate the socket (`docker.socket` owns it), so the problem may never show up until the first upgrade;
- the proxy answers every request with `503`. DockYARP keeps retrying and **keeps serving the routes it already
  has**, so the sites still work. But discovery is frozen: new containers, label changes and certificates for new
  hosts are all ignored until the proxy restarts. Nothing fails visibly.

The examples in this documentation prevent this with a **self-healing healthcheck** on the proxy:

```yaml
  dockerproxy:
    healthcheck:
      test: ["CMD-SHELL", "wget -q -O /dev/null http://127.0.0.1:2375/_ping || kill 1"]
      interval: 30s
      timeout: 5s
      retries: 3
      start_period: 10s
    restart: unless-stopped
```

- Docker **never restarts a container just because it is unhealthy**. So when `/_ping` fails, the probe stops the
  proxy's main process itself (`kill 1`, haproxy).
- The **restart policy is required**: `unless-stopped` or `always` starts the proxy again, and Docker sets up its
  mounts afresh, on the current socket. Without a restart policy, the probe just stops the proxy.
- DockYARP reconnects on its own (backoff capped by `Docker:MaxReconnectDelay`, 30 s by default) and runs a full
  reconciliation, so it picks up everything that changed in the meantime. Recovery takes about a minute.
- The probe relies on the `tecnativa/docker-socket-proxy` image: it has `sh` and `wget`, runs haproxy as PID 1,
  and always allows `/_ping`. Recheck these points if you switch to another socket proxy image.

**Alternatives**, if you prefer to handle it on the host:

- **systemd drop-in** on `docker.service` with `ExecStartPost=` restarting the proxy containers: covers every
  daemon restart, but lives outside the compose file and must be set up on each host.
- **apt hook** (`DPkg::Post-Invoke` in `/etc/apt/apt.conf.d/`) that restarts the proxy: targets the exact trigger,
  but only on Debian/Ubuntu, and it runs after every package operation.
- **A second Docker socket in a dedicated directory** (an extra `-H unix:///run/docker-proxy/docker.sock` for
  dockerd), **mounted as a directory**: the mount can never go stale, but you have to own the daemon's
  configuration (`docker.service`/`docker.socket`).
- **A direct socket mount** into DockYARP (`group_add`, see the repository's `examples/docker-compose.group-add.yml`)
  is not an alternative: it has the **same** stale-mount exposure, DockYARP's image has no shell or `wget` to run a
  self-healing probe, and it gives DockYARP itself access to the Docker API. If you use it anyway, pair it with one
  of the host-level options above.

## Troubleshooting

### Discovery stopped but traffic still flows

New containers or label changes are ignored, and no certificate is requested for a new host, while existing sites
keep working.

1. **Look at the logs.** DockYARP repeats
   `Docker watch ended or failed (attempt N); reconnecting in 00:00:30` (often first with
   `Invalid chunk header encountered`, then `ServiceUnavailable 503`), and the socket proxy logs `503 … SC--` for
   every request.
2. **If the admin API is enabled**, `GET /api/health` reports `"status": "Degraded"` and
   `"discovery": "disconnected"`.
3. **Compare the socket inodes** on the host and inside the proxy:

   ```bash
   ls -i /var/run/docker.sock
   docker compose exec dockerproxy ls -i /var/run/docker.sock
   ```

   Different numbers mean the proxy holds a stale mount (see
   [above](#socket-proxy-recovering-from-a-recreated-docker-socket)).
4. **Fix it now** with `docker compose restart dockerproxy`. DockYARP reconnects within its backoff delay and
   catches up. Then add the healthcheck so it does not happen again.
