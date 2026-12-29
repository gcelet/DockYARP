# Tasks

## 1. Discovery (AG-DD)

- [x] 1.1 Keep the hosts of excluded containers, classic and multiports, with an empty cluster (D1, D2, D7). Verify
  with `ContainerMapperTests`: only `starting`, only `unhealthy`, healthy sibling listed after an excluded one with
  different labels, host declared both ways, excluded container without an address, unusable labels.
- [x] 1.2 Add `Docker:RouteStartingContainers` and pass it to the mapper (D5). Verify with tests: only `starting`,
  `starting` with a healthy sibling, `starting` with an `unhealthy` one, `unhealthy` alone.
- [x] 1.3 Verify with a reconciler test that a host goes from no endpoint to one when its container becomes healthy.

## 2. Response (AG-RP)

- [x] 2.1 Add the middleware that answers `503` with `Retry-After: 10` for a cluster without destinations (D3).
  Verify with integration tests: status and header, custom `503.html` keeps the header, unknown host still gets the
  default response, protected host answers `401`. The absence of YARP warnings is checked in 5.2.
- [x] 2.2 Verify precedence with integration tests (D4): default host, wildcard, shorter path, excluded default host.
- [x] 2.3 Verify with tests that such a host is redirected to HTTPS and listed among the hosts to certify (D6).

## 3. Admin view (AG-AA)

- [x] 3.1 Show "no available container" in the dashboard cell. Verify with a dashboard test, and check that
  `/api/clusters` returns an empty `endpoints` list.

## 4. Documentation (AG-DOC)

- [x] 4.1 Update `docs-site/content/en/docs/configuration.md`, `features.md`, `migrating-from-nginx-proxy.md`,
  `docs/docker-discovery.md` and `docs/testing.md`. Verify by grepping the docs for `unhealthy` and `starting`, and
  run the `Docs` build.

## 5. Verification (AG-DD)

- [x] 5.1 Change the E2E `UnhealthyBackend_IsExcluded` to expect `503` with `Retry-After` instead of the default
  host. Run the Fallout `Test` and `E2E` gates.
  Measured 2026-12-29: 667 tests and 44 E2E tests pass.
- [x] 5.2 On the real application with a Docker container whose health check is slow, verify `503` then `200` without
  a restart, and `200` at once with the opt-in.
  Measured 2026-12-29 with a check that passes after about 18 s: `503` with `Retry-After: 10` until then, `200` after,
  `200` at once with the opt-in, `404` for an unknown host and after the container stops, no YARP warning.
- [x] 5.3 Run the AOT/trim spike (`docs/aot-readiness.md`). Verify the warning count stays at 1.
  Measured 2026-12-29: 1 (the known BouncyCastle IL3050).
- [x] 5.4 Run `npx @fission-ai/openspec@latest validate add-starting-container-response --strict`. Verify it passes.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: flip the health-aware row to ✅ on archive.
