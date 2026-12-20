## Context
Hugo 0.170.0 (2026-11-13) removed LibSass and the extended edition. `css.Sass`/`toCSS` now always uses Dart Sass,
which Hugo runs as an external `sass` binary (embedded protocol) found on `PATH`. The `hugo-extended` npm package
still works, because Hugo publishes `hugo_extended_*` archive aliases, but it ships a Hugo without Sass. Docsy made
the move in 0.17.0 (`transpiler: dartsass`, `sass-embedded` as an npm devDependency, `@import` fixes in its SCSS)
and released 0.18.1 on 2026-11-01. Our submodule is v0.16.1-dev, our `head.html` override is a v0.16 copy, and
the build runs `npm ci` → `npm install --prefix themes/docsy/theme` (theme deps) → `npm run build` (`hugo --minify`).

## Goals / Non-Goals
**Goals:** a green, reproducible docs build on current dependencies; a theme and toolchain that stay current
through Renovate; a broken docs update can no longer automerge.

**Non-Goals:** Dart Sass 2.x (`migrate-docs-to-dart-sass-2`); swapping `hugo-extended` for another Hugo
installer; any content change; the `Publish image` Trivy failure.

## Decisions

### D1 — Dart Sass through the `sass-embedded` npm package
npm adds `node_modules/.bin` to `PATH` for `npm run build`, so Hugo finds `sass` with no CI step, no Fallout
change and no ambient install. This is exactly Docsy's setup, and the compiler binary comes from npm's
per-platform optional dependencies, which works the same on Windows and Linux. Alternatives: a Dart Sass install
step in `docs.yml` (duplicates build logic in YAML, against the single-Fallout-path rule), or pinning Hugo ≤ 0.169
(stays on deprecated LibSass, against the goal of being current).

### D2 — `sass-embedded` latest 1.x, not 2.x
Dart Sass 2.0.0 (2026-12-16) removes `darken()`, slash division and more. Docsy 0.18.1 is tested on 1.106.1, and
Bootstrap 5.3.8 announces no Sass 2 support. We take the latest 1.x (`^1.109.0`). Renovate opens the 2.x major as
a non-automerged PR, tracked by `migrate-docs-to-dart-sass-2`.

### D3 — Docsy v0.18.1, submodule on the `release` branch
`.gitmodules` points at `https://github.com/docsy/docsy.git` (the repository moved; the old URL only redirects)
with `branch = release`, whose HEAD is the v0.18.1 tag commit (`9cb7b33d`). Docsy's `main` carries unreleased work
and is not tracked. Upgrade notes that apply to us:
- **Dart Sass**: handled by D1. Docsy 0.17 also silences Sass deprecation warnings in site builds.
- **Font Awesome 6.7 → 7.3**: icons now render at a uniform width. Our SCSS never reaches into Font Awesome's Sass;
  visual check only (`fab fa-docker` / `fa-github` links, landing feature icons).
- **jQuery dropped** (0.18): see D4.
- **Breadcrumb markup** (0.17): we don't customize breadcrumbs.
- **`postinstall` → `install:theme-deps`** (0.17): no impact, since the `Docs` target already runs the theme-deps
  install directly (`npm install --prefix themes/docsy/theme --omit=dev --omit=peer`).
- **Plugins** (0.18; Mermaid, click-to-copy, …): defaults kept. Mermaid only loads on pages with a diagram.
- Node ≥ 24, as before.

### D4 — Re-sync the head override; drop jQuery, keep self-hosted Lunr
The override exists only to self-host scripts (the search requirement forbids CDN requests). The new copy starts
from Docsy 0.18.1's `head.html` (llms.txt `describedby` link, `algolia/head.html` partial) with one DockYARP
change: Lunr from `/js/lunr-2.3.9.min.js` instead of unpkg. jQuery is gone from Docsy and from our site (nothing
references it), so the script tag and `static/js/jquery-3.7.1.min.js` are removed. `favicons.html` and
`navbar-logo.html` stay project overrides; the build and a page check confirm Hugo still picks them up.

### D5 — Project SCSS ready for Dart Sass 2.0
`_styles_project.scss` uses `@import "fonts_project"` and `darken($dy-violet, 6%)`. `darken()` becomes
`color.adjust($dy-violet, $lightness: -6%)` (same result) with `@use "sass:color"`. `@import` stays: Docsy's entry
point imports the project files and Dart Sass 2.0 still supports `@import` (deprecated, not removed), and moving
to `@use` would cut our partials off Docsy/Bootstrap variables (`$border-radius`, `$font-family-monospace`).

### D6 — Renovate: track the submodule, gate every Renovate PR on the docs build
- `"git-submodules": { "enabled": true }` with a rule grouping it as "Docsy theme" (it follows the `release`
  branch from `.gitmodules`).
- The `Renovate full gate` workflow (`renovate-gate.yml`), already a **required** check on develop and active only
  for `renovate[bot]`, runs `./build.sh Release Docs` instead of `Release`. GitHub auto-merge waits for required
  checks, so any Renovate update that breaks the docs build cannot automerge, whatever its manager: npm, the
  submodule, and also a Fallout or GitHub Actions bump that breaks the docs without touching `docs-site/`. The job
  name stays unchanged, because it is the required-check context.
- Rejected: making `Build docs` (docs.yml) required, because it is path-filtered and every non-docs PR would wait
  for a check that never runs. Also rejected: `platformAutomerge: false` for docs updates. It only covers the
  npm/submodule managers, and it delays merges to the next Renovate run.

## Risks / Trade-offs
- [Docsy 0.18's SCSS or templates clash with our overrides] → the local `Docs` build plus a visual pass in both
  themes before commit.
- [Dart Sass renders Bootstrap's color math at full precision (Docsy notes sub-pixel/serialization diffs)] →
  accepted; the visual check covers it.
- [Renovate's submodule updates are commit bumps on `release`, not tag names] → acceptable, since Docsy only
  advances `release` at release time.
