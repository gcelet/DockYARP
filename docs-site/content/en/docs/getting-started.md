---
title: Getting started
weight: 1
description: Run DockYARP and expose your first container.
---

## Run the proxy

DockYARP watches the Docker socket and routes to containers based on their labels. Its runtime image is
non-root, so it cannot open `/var/run/docker.sock` directly — it reaches the Docker API through a read-only
[socket proxy](https://github.com/Tecnativa/docker-socket-proxy) instead:

```yaml
services:
  dockerproxy:
    image: tecnativa/docker-socket-proxy
    environment:
      CONTAINERS: "1"
    volumes:
      - /var/run/docker.sock:/var/run/docker.sock:ro
    healthcheck:   # self-healing, see Deployment > "Socket proxy: recovering from a recreated Docker socket"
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
      - certs:/certs
    depends_on: [dockerproxy]

volumes:
  certs:
```

```bash
docker compose up -d
```

Keep the proxy's `healthcheck` and `restart` policy: they bring the proxy back if a Docker upgrade recreates the
socket, which would otherwise freeze discovery silently. See
[Deployment](/docs/deployment/#socket-proxy-recovering-from-a-recreated-docker-socket).

The admin API and dashboard are off by default (`AdminApi:Surface: Disabled`) — see
[Examples](/docs/examples/#dedicated-admin-host-with-its-own-https-certificate) to turn them on.

## Expose a container

Add nginx-proxy-compatible labels to any container. DockYARP picks it up live — no restart needed.

```yaml
services:
  web:
    image: my-app
    labels:
      - "VIRTUAL_HOST=app.example.io"
      - "VIRTUAL_PORT=8080"
```

The container is now served at `http://app.example.io/`.

## Add automatic TLS

Declare `LETSENCRYPT_HOST` (and a contact email) to have a certificate provisioned and renewed for the host:

```yaml
    labels:
      - "VIRTUAL_HOST=app.example.io"
      - "VIRTUAL_PORT=8080"
      - "LETSENCRYPT_HOST=app.example.io"
      - "LETSENCRYPT_EMAIL=admin@example.io"
```

{{% alert title="Tip" color="primary" %}}
Labels are read live — DockYARP does not need a restart when a container starts, stops, or changes labels.
{{% /alert %}}

## Next steps

- [Configuration](/docs/configuration/) — the full label and application-config reference.
- [Features](/docs/features/) — what DockYARP does at runtime (discovery, routing, TLS, admin API…).
- [Examples](/docs/examples/) — copy-pasteable recipes for common setups.
- [Architecture](/docs/architecture/) — how discovery, routing (YARP), and TLS fit together.
- [Deployment](/docs/deployment/) — running DockYARP in production.
