# Tasks

## 1. Selection (AG-DD)

- [x] 1.1 Add `DOCKYARP_NETWORK` to `DockerLabels` and make the selector return how it chose (D1, D2, D3). Verify with
  `NetworkAddressSelectorTests`: container choice over the global one, unknown name, network without address, network
  the proxy does not share, proxy networks unknown, single candidate, `ingress` not counted, and the existing cases
  unchanged.
- [x] 1.2 Build the message in `DockerContainerSource` from labels and environment variables. Verify with unit tests on
  pure helpers: both messages, no usable network, host network mode, environment variable over label.

## 2. Warnings (AG-DD)

- [x] 2.1 Log it from `DiscoveryReconciler`, once per container (D4). Verify with tests: one line over several passes,
  again when the message changes, again for a recreated container, none without a declared host.

## 3. Documentation (AG-DOC)

- [x] 3.1 Update `docs-site/content/en/docs/configuration.md` and `features.md`, `docs/labels-reference.md` and
  `docs/docker-discovery.md`. Verify by grepping the docs for `PreferredNetwork`, and run the `Docs` build.

## 4. Verification (AG-DD)

- [x] 4.1 Run the Fallout `Test` and `E2E` gates.
  Measured 2026-12-29: 682 tests and 44 E2E tests pass.
- [x] 4.2 Repeat the reproduction of `design.md`. Verify the warning names both networks, and that
  `DOCKYARP_NETWORK` turns the `502` into `200`, without a warning.
  Measured 2026-12-29: both as expected; an unusable name is reported with the usable ones and the host still answers.
- [x] 4.3 Run the AOT/trim spike (`docs/aot-readiness.md`). Verify the warning count stays at 1.
  Measured 2026-12-29: 1 (the known BouncyCastle IL3050).
- [x] 4.4 Run `npx @fission-ai/openspec@latest validate add-per-container-network-selection --strict`.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
- `openspec/backlog/parity.md`: flip the network selection row to ✅ on archive.
