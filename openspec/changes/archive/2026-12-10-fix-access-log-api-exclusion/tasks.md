# Tasks

## 1. Exclusion by endpoint (AG-AA)

- [x] 1.1 Add the `AccessLogExclusion` marker (D1) and put it on the scrape endpoint in `AdminEndpointMapping`.
  Verify the build is clean (`TreatWarningsAsErrors`).
- [x] 1.2 Change `AccessLogMiddleware` to skip the entry after `next` when the endpoint carries the marker, and set
  the `ExcludedPathPrefixes` default to `[]` (D3). Verify with `AccessLogMiddlewareTests`: an endpoint with the
  marker → no entry; a request with no endpoint (proxied) under `/api` → one entry; a configured prefix → no entry.
- [x] 1.3 Pin the binder behavior (D3). Verify with a test that binds `AccessLog:ExcludedPathPrefixes:0=/static`
  from in-memory configuration and gets exactly `["/static"]`.
- [x] 1.4 End to end in-process. Verify with a `WebApplicationFactory` test in `tests/DockYarp.IntegrationTests`
  with `AdminApi:Host` set: `/metrics` on the admin host → no entry; `/api/login` proxied on a backend host
  answering `401` → one entry with status `401`; an admin API call without a key → one entry.

## 2. Client address normalization (AG-AA)

- [x] 2.1 Add the address helper (D4) and use it for `RemoteIp` in `AccessLogFields.Build`. Verify with
  `AccessLogFieldsTests`: `::ffff:203.0.113.7` → `203.0.113.7`; `2001:db8::7` unchanged; `null` → empty.

## 3. Documentation (AG-DOC)

- [x] 3.1 Update `docs-site/content/en/docs/configuration.md` (`ExcludedPathPrefixes`: default none, applies on every
  host, configured items are the whole list), `features.md` (what is and is not logged, `RemoteIp` form) and
  `docs/admin-api.md`. Verify by grepping `docs-site/`, `docs/` and `README.md` for `/metrics`, `/api` next to
  "exclud" and fixing any stale mention.

## 4. Verification (AG-AA)

- [x] 4.1 Run the Fallout `Test` gate. Verify it is green.
- [x] 4.2 Check the AOT/trim warning count does not grow (`docs/aot-readiness.md`). Verify on a machine with the C++
  toolchain, or record it as pending. Measured 2026-12-10: 1 warning (the known BouncyCastle IL3050), equal to
  the baseline.
- [x] 4.3 Run `npx @fission-ai/openspec@latest validate fix-access-log-api-exclusion --strict`. Verify it passes.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: update the "Access logging" row note on archive.
