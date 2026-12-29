# Tasks

## 1. Build context (AG-DEP)

- [x] 1.1 Rewrite `.dockerignore` as an allow-list (D1, D2). Verify by building the image from a working copy that
  has `.fallout/temp` and an installed docs site: the transferred context stays under 10 MB. Measured 2026-12-29: 1.4 MB.
- [x] 1.2 Verify that the published content is unchanged: the files under `/app` have the same hashes as in an image
  built from the same sources with the old `.dockerignore`. Measured 2026-12-29: 52 files, all identical.
- [x] 1.3 Verify that an unknown top-level folder stays out of the context.

## 2. Documentation (AG-DOC)

- [x] 2.1 Mention the allow-list in `docs/deployment.md`, next to the image build.

## 3. Verification (AG-DEP)

- [x] 3.1 Run the Fallout `E2E` gate, which builds and runs the image. Verify it is green.
  Measured 2026-12-29: 44 tests pass.
- [x] 3.2 Run `npx @fission-ai/openspec@latest validate trim-docker-build-context --strict`. Verify it passes.

## Workflow follow-up

- Commit 1: implementation. Commit 2: `/opsx:archive` (spec sync, change move, backlog item removal).
