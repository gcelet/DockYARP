# Tasks

## 1. Effective limit (AG-RP)

- [x] 1.1 Add the options type bound from `Proxy` (D1), refusing a negative value at startup. Verify with tests:
  default, configured value, `0`, negative value.
- [x] 1.2 Apply the effective limit in `RequestBodySizeMiddleware` (D2, D3). Verify with unit tests: global limit
  used, per-route limit higher and lower than the global one, `0` in each place, read-only feature left alone, no
  route left alone.

## 2. Label (AG-DD)

- [x] 2.1 Accept `0` in `DOCKYARP_MAX_BODY_SIZE`, for classic and multiports routes, and adapt the warning text.
  Verify with `ContainerMapperTests`: `0` is mapped without a warning; `-1` and `abc` are ignored with one.

## 3. Log line (AG-RP)

- [x] 3.1 Log the D4 warning for a declared and for a chunked oversized body. Verify with tests: one line with host,
  limit and source, no line for a `413` sent by the backend.
- [x] 3.2 Add integration tests on a real Kestrel listener (`TestServer` enforces no body limit) with a small global
  limit: a declared oversized body gets `413` and the backend is not contacted; a chunked one gets `413`; with `0`, a
  body above 30,000,000 bytes reaches the backend.

## 4. Documentation (AG-DOC)

- [x] 4.1 Update `docs-site/content/en/docs/configuration.md` (new key, `0` in the label row),
  `migrating-from-nginx-proxy.md` (`client_max_body_size`), `docs/labels-reference.md` and `README.md`. Verify by
  grepping the docs for `MAX_BODY_SIZE` and `client_max_body_size`.

## 5. Verification (AG-RP)

- [x] 5.1 Run the Fallout `Test` gate, and the `E2E` gate since a label changes (`MaxBodySize_RejectsOversizedBody`).
  Measured 2026-12-29: 643 tests and 44 E2E tests pass.
- [x] 5.2 Run the AOT/trim spike (`docs/aot-readiness.md`). Verify the warning count stays at 1.
  Measured 2026-12-29: 1 (the known BouncyCastle IL3050).
- [x] 5.3 Repeat the measurements of `design.md` on the real application. Verify a declared oversized upload leaves
  the short line and no stack trace.
- [x] 5.4 Run `npx @fission-ai/openspec@latest validate add-global-max-body-size --strict`. Verify it passes.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: flip the `client_max_body_size` row to ✅ on archive.
