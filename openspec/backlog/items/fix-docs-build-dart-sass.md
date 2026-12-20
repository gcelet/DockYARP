---
id: fix-docs-build-dart-sass
capability: documentation
agent: AG-DOC
tier: B-runtime
priority: high
status: proposed
nginx-proxy: (internal finding — docs build broken by an upstream Hugo change, no parity row)
provenance: 2026-12-20 CI diagnosis (Docs workflow red on develop since Renovate PR #88, 2026-12-15)
---

## Why
The documentation site no longer builds: `toCSS … no Dart Sass binary found in $PATH`. Renovate PR #88 bumped
`hugo-extended` `^0.168.0` → `^0.172.0`, and Hugo 0.170.0 removed LibSass and the extended edition — Dart Sass is
now the only Sass transpiler and must be installed separately. The site has not been published since.

Two process gaps let it happen: the Docsy submodule is invisible to Renovate (frozen at v0.16.1-dev while Docsy
0.17/0.18 already moved to Dart Sass), and the docs PR automerged with a red `Build docs` check because develop's
required checks only cover the .NET gate.

## DockYarp today
- `docs-site/package.json`: `hugo-extended`, `postcss`, `postcss-cli`, `autoprefixer`; no Sass compiler.
- Docsy submodule at `62f3ca81` (v0.16.1-dev, `github.com/google/docsy`), not tracked by Renovate.
- `docs-site/layouts/_partials/head.html`: v0.16 copy with self-hosted jQuery + Lunr.
- Project SCSS uses `@import` and the global `darken()` (removed in Dart Sass 2.0).
- `renovate.json`: `platformAutomerge: true` → GitHub auto-merge waits only for required checks.

## Proposed change (sketch)
- Add `sass-embedded` (latest 1.x) as a docs-site devDependency; upgrade Docsy to v0.18.1 (`docsy/docsy`, track
  its `release` branch); re-sync the head override (drop jQuery, keep self-hosted Lunr); make the project SCSS
  Dart Sass 2.0-ready.
- Let Renovate track the submodule, and make docs-site dependency updates automerge only once every check passed.

## Acceptance criteria (→ scenarios)
- **WHEN** the `Docs` target runs on a clean checkout **THEN** the site builds with the pinned Hugo + Dart Sass.
- **WHEN** the site is served **THEN** it renders in light and dark themes, search works offline, and no request
  goes to a CDN for jQuery or Lunr.
- **WHEN** a Renovate docs-site update breaks the docs build **THEN** it is not automerged.
- **WHEN** Docsy publishes a new release **THEN** Renovate proposes the submodule bump.
