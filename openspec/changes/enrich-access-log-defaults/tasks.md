# Tasks

## 1. Escaping (AG-SEC)

- [x] 1.1 Add the D4 escaping helper (`AccessLogFields.Escape`, source-generated regex) and apply it to every
  request-derived catalog value. Verify with `AccessLogFieldsTests`: LF, CR, ESC, and a `U+0085` become `\x0A`,
  `\x0D`, `\x1B`, `\x85`; a value without control characters is returned as the same instance.

## 2. Default entry and rendered message (AG-AA)

- [x] 2.1 Change the `AccessLog.Request` template to D1, passing the formatted client address and the escaped
  method, host and path. Verify with `AccessLogMiddlewareTests`: the rendered default line starts with the client
  address and contains `responded`.
- [x] 2.2 Add `AccessLogEntry` (D2) and use it for custom-field entries. Verify with a test that its `ToString()`
  equals the rendered line and that it exposes the selected pairs; then run DockYarp once with
  `Logging__Console__FormatterName=json` and `AccessLog__Fields__0=Path` and check `State.Message` by eye.

## 3. Serving application fields (AG-AA)

- [x] 3.1 Add `RouteId`, `ClusterId`, `Destination` to the catalog (D3). Verify with `AccessLogFieldsTests` (no proxy
  feature → empty strings) and with `AccessLogIntegrationTests` (a proxied request with these fields selected logs
  the cluster id and the backend address).

## 4. End to end in-process (AG-SEC)

- [x] 4.1 Verify with an `AccessLogIntegrationTests` case that a proxied request for `/a%0Ab` produces one entry
  whose rendered text contains `/a\x0Ab` and no raw line feed. The in-process `TestServer` decodes `%0A` and `%1B`
  like Kestrel, so the test sends the encoded path `/a%0Ab%1Bc` (the Kestrel behavior is recorded in
  `design.md`).

## 5. Documentation (AG-DOC)

- [x] 5.1 Update `docs-site/content/en/docs/features.md` (default line, new fields, escaping),
  `configuration.md` (`Fields` catalog) and `docs/admin-api.md`. Verify by grepping `docs-site/`, `docs/` and
  `README.md` for the old field list and the old default line.

## 6. Verification (AG-AA)

- [x] 6.1 Run the Fallout `Test` gate. Verify it is green.
- [x] 6.2 Run the AOT/trim spike (`docs/aot-readiness.md`, works on this laptop). Verify the count stays at 1.
  Measured 2026-12-10: 1 (the known BouncyCastle IL3050).
- [x] 6.3 Run `npx @fission-ai/openspec@latest validate enrich-access-log-defaults --strict`. Verify it passes.
- [ ] 6.4 After the PR scan, check that CodeQL `cs/log-forging` alerts #1 and #2 are closed.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: update the "Access logging" row note on archive.
