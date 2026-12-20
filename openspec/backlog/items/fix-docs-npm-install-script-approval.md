---
id: fix-docs-npm-install-script-approval
capability: documentation
agent: AG-DOC
tier: B-runtime
priority: medium
status: backlog
nginx-proxy: (internal finding — docs toolchain, no parity row)
provenance: 2026-12-20, warning seen during fix-docs-build-dart-sass (`build.ps1 Docs`, npm 11.20.0)
---

## Why
`npm ci` in `docs-site/` warns: `1 package has install scripts not yet covered by allowScripts: hugo-extended@0.172.2
(postinstall: node postinstall.js)`. That `postinstall` downloads the Hugo binary: if a later npm turns this
warning into a block, `npm ci` succeeds but no Hugo is installed, and the docs build fails, on CI as well as
locally. Today the script still runs (a clean `npm ci` yields a working Hugo).

## DockYarp today
- `docs-site/package.json` has no `allowScripts` field; the warning shows on every Fallout `Docs` run.
- `npm install-scripts approve hugo-extended` writes `"allowScripts": { "hugo-extended@0.172.2": true }`. It is
  **pinned to the version** by default, so every Renovate bump would fall out of the approval. Note: on npm
  11.20.0 `--dry-run` is ignored and the command writes `package.json`.
- CI runs the npm bundled with Node 24 (`actions/setup-node`), which may differ from the local npm 11.20.

## Proposed change (sketch)
- Approve the one package that needs its install script, unpinned (`--no-allow-scripts-pin` →
  `"hugo-extended": true`), so Renovate bumps stay covered. Leave other packages denied by default.
- Check the warning is gone locally and in CI, and that a clean `npm ci` still installs Hugo.
- Optional: once Docsy releases `@docsy/hugo-gh-installer` (on Docsy `main`, not in 0.18.1), consider replacing
  `hugo-extended` (whose name predates Hugo 0.170 dropping the extended edition) and its install script altogether.

## Acceptance criteria (→ scenarios)
- **WHEN** the `Docs` target runs on a clean checkout **THEN** npm reports no install script awaiting approval and
  the site builds.
- **WHEN** Renovate bumps `hugo-extended` **THEN** its install script is still approved without a manual step.
