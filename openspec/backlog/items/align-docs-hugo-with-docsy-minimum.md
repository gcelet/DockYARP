---
id: align-docs-hugo-with-docsy-minimum
capability: documentation
agent: AG-DOC
tier: B-runtime
priority: low
status: backlog
nginx-proxy: (internal finding — docs toolchain, no parity row)
provenance: 2026-12-29, left open by upgrade-docsy-0-19
---

## Why
Docsy 0.19 requires Hugo 0.173.1 or later, for the security fixes of Hugo 0.173.0/0.173.1. On 2026-12-29 the
`hugo-extended` npm package stops at 0.172.2, although Hugo itself is at 0.173.2. The docs build therefore runs
below the theme's declared minimum and logs a warning.

## DockYarp today
`docs-site/package.json` pins `hugo-extended` `^0.172.0`; CI builds the docs on Node 24.

## Proposed change (sketch)
- If `hugo-extended` publishes 0.173.1 or later: take the Renovate bump, nothing else to do.
- If it does not: replace it with `@docsy/hugo-gh-installer` (Docsy's own choice since 0.19), which requires
  Node 26 in CI and locally. Doing so also makes `fix-docs-npm-install-script-approval` moot.

## Acceptance criteria (→ scenarios)
- **WHEN** the `Docs` target runs **THEN** Hugo is at or above the theme's minimum and no compatibility warning is
  logged.
