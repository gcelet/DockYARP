# Tasks

## 1. Default leak (AG-SEC)

- [x] 1.1 Add `Yarp.ReverseProxy.Forwarder.HttpForwarder: Warning` to `src/DockYarp.App/appsettings.json` (D1).
  Verify with an `AccessLogIntegrationTests` case that records **every** category: a proxied request with
  `?apikey=<secret>`, one to a backend that refuses the connection, and `Logging:LogLevel:Default=Debug` leave the
  secret in no entry. Check that the test fails without the new line.

## 2. Access-log masking (AG-SEC)

- [x] 2.1 Add the masking type (D2, D3). Verify with unit tests: each matching rule of D3 (case, encoded name, full
  name only, empty value, no `=`, repeated parameter, order kept, same instance when nothing is masked), and a
  `Referer` with a fragment, without a query, and with an invalid URI.
- [x] 2.2 Add `AccessLogOptions.MaskedQueryParameters` and apply the masking to `Query` and `Referer` in the catalog.
  Verify with a configuration-binding test (one configured name is masked and the built-in ones still are) and an
  integration test with `AccessLog:Fields` = `Query`, `Referer`.

## 3. Documentation (AG-DOC)

- [x] 3.1 Update `docs-site/content/en/docs/configuration.md` (new key, built-in names, warning on log levels),
  `features.md` and `docs/admin-api.md`. Verify the names against the code, and grep `docs-site/`, `docs/` and
  `README.md` for other text on `Query`, `Referer` or `Proxying to`.

## 4. Verification (AG-SEC)

- [x] 4.1 Run the Fallout `Test` gate. Verify it is green.
- [x] 4.2 Run the AOT/trim spike (`docs/aot-readiness.md`). Verify the warning count does not increase.
  Measured 2026-12-29: 1 (the known BouncyCastle IL3050).
- [x] 4.3 Run the application with a static route and send `?apikey=…` requests. Verify the console output has no
  secret with the default configuration, and shows `***` with `AccessLog__Fields__0=Query`.
- [x] 4.4 Run `npx @fission-ai/openspec@latest validate fix-secrets-in-request-logs --strict`. Verify it passes.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: update the "Access logging" and "Custom `LOG_FORMAT` template" row notes on archive.
