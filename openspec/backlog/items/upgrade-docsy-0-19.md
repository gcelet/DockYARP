---
id: upgrade-docsy-0-19
capability: documentation
agent: AG-DOC
tier: B-runtime
priority: medium
status: proposed
nginx-proxy: (internal finding — docs toolchain, no parity row)
provenance: 2026-12-29 CI review — Renovate PR #96 (Docsy 0.18.1 → 0.19.0) cannot automerge
---

## Why
Renovate PR #96 moves the Docsy submodule to v0.19.0 and fails `Build docs` and the full gate, so it falls out of
the Renovate automerge exemption: Docsy 0.19 removed the partial `td/root-page.html`, which our copy of
`_partials/head.html` still calls.

## DockYarp today
- `docs-site/layouts/_partials/head.html` is a copy of Docsy 0.18.1's file with one change (self-hosted Lunr).
- Docsy 0.19 declares Hugo 0.173.1 as its minimum. The `hugo-extended` npm package stops at 0.172.2, so the build
  logs a compatibility warning (it is not what fails the build).

## Proposed change (sketch)
Move the submodule to v0.19.0, re-sync the override, check the visible changes (breadcrumbs), and keep
`hugo-extended` for now; the Hugo gap is tracked by `align-docs-hugo-with-docsy-minimum`.

## Acceptance criteria (→ scenarios)
- **WHEN** the `Docs` target runs with Docsy 0.19.0 **THEN** the site builds.
- **WHEN** the site is viewed in light or dark mode **THEN** navigation, breadcrumbs and offline search work, with
  no CDN request.
- **WHEN** the change is merged **THEN** Renovate PR #96 is closed as superseded.
