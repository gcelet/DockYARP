# Tasks

## 1. Self-healing healthcheck in every socket-proxy example (AG-DOC / AG-DEP)

- [x] 1.1 `docker-compose.yml` (reference stack): add the D1 healthcheck to `dockerproxy` with a comment explaining
  `kill 1` and pointing to the deployment docs (`restart: unless-stopped` is already there).
- [x] 1.2 `docs-site/content/en/docs/deployment.md`: add the healthcheck to the Compose example's `dockerproxy`.
- [x] 1.3 `docs-site/content/en/docs/getting-started.md`: add the healthcheck and `restart: unless-stopped` to
  `dockerproxy`, plus one sentence linking to the deployment section.
- [x] 1.4 `docs-site/content/en/docs/examples.md` base stack: add the healthcheck and `restart: unless-stopped`,
  plus one sentence linking to the deployment section.
- [x] 1.5 `docs-site/content/en/docs/migrating-from-nginx-proxy.md`: add the healthcheck and
  `restart: unless-stopped` to both worked examples' `dockerproxy`.
- [x] 1.6 `docs/deployment.md`: add the healthcheck and restart policy to the socket-proxy snippet.
- [x] 1.7 Verify: grep `docker-socket-proxy` across `docs-site/`, `docs/`, `README.md`, `examples/` and
  `docker-compose.yml`. Every proxy service has the healthcheck and a restart policy.

## 2. Explanation, alternatives and troubleshooting (AG-DOC)

- [x] 2.1 `docs-site/content/en/docs/deployment.md`: add the section `Socket proxy: recovering from a recreated
  Docker socket` (D2): the cause, the silent effect, the healthcheck rationale (`kill 1`, a required restart
  policy, the image assumptions) and the D3 alternatives with their trade-offs.
- [x] 2.2 `docs-site/content/en/docs/deployment.md`: add `## Troubleshooting` → `### Discovery stopped but traffic
  still flows`: compare the host and proxy inodes, the log pattern, haproxy `503 … SC--`, `GET /api/health`
  (`Degraded` / `discovery: disconnected`), and the immediate fix `docker compose restart dockerproxy`.
- [x] 2.3 `examples/docker-compose.group-add.yml` + `docs/deployment.md` group-add paragraph: state the same
  exposure and that the image cannot self-heal it (D4).
- [x] 2.4 Check names against the code: the log message (`DiscoveryLog`), the health statuses
  (`AdminMapper.ResolveHealth`), and `Docker:MaxReconnectDelay` and its default (`DockerDiscoveryOptions`).

## 3. Validation

- [x] 3.1 `docker compose -f docker-compose.yml config` parses the reference stack with the healthcheck.
- [x] 3.2 Build the docs site (`hugo` in `docs-site/`) without errors.
- [x] 3.3 `openspec validate add-doc-socket-proxy-stale-mount --strict` passes.
