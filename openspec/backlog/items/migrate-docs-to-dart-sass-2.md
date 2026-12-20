---
id: migrate-docs-to-dart-sass-2
capability: documentation
agent: AG-DOC
tier: C-doc
priority: low
status: backlog
nginx-proxy: (internal finding — docs toolchain currency, no parity row)
provenance: 2026-12-20, deferred from fix-docs-build-dart-sass
---

## Why
Dart Sass 2.0.0 (2026-12-16) removes `darken()`/`lighten()` and friends, slash division, and other long-deprecated
features. `fix-docs-build-dart-sass` stays on `sass-embedded` 1.x because Docsy 0.18.1 is only tested on 1.106 and
Bootstrap 5.3 does not announce Sass 2 support. The project's own SCSS is already made 2.0-ready by that change;
what remains is upstream readiness.

## DockYarp today
`sass-embedded` 1.x in `docs-site/package.json`. Renovate opens the 2.x major as a PR that never automerges
(`major.automerge = false`); it is expected to stay red until Docsy/Bootstrap support Sass 2.

## Proposed change (sketch)
- Wait for a Docsy release that declares Sass 2 support (and the Bootstrap version it vendors).
- Bump `sass-embedded` to 2.x with that Docsy release; build, check light/dark rendering.

## Acceptance criteria (→ scenarios)
- **WHEN** the docs build runs with `sass-embedded` 2.x **THEN** it succeeds with no Sass errors and the site
  renders unchanged in light and dark themes.

## Notes / risks / references
- Dart Sass 2.0.0 release notes: https://github.com/sass/dart-sass/releases/tag/2.0.0
