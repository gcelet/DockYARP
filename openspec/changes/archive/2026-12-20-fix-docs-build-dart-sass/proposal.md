## Why
The documentation site has not built since 2026-12-15 (`toCSS … no Dart Sass binary found in $PATH`), so nothing
has been published since. Renovate PR #88 moved `hugo-extended` to `^0.172.0`, and **Hugo 0.170.0 removed LibSass
and the extended edition**: Dart Sass is now the only Sass transpiler, and it is an external binary Hugo looks up
on `PATH`. Docsy handled this upstream in 0.17 (default transpiler `dartsass`, `sass-embedded` installed through
npm, SCSS fixes for Dart Sass), but our Docsy submodule is still v0.16.1-dev: Renovate does not track git
submodules by default. The breaking PR still automerged with a red `Build docs` check, because GitHub auto-merge
only waits for develop's required checks, which cover the .NET gate only.

## What Changes
- Add `sass-embedded` (latest 1.x) as a docs-site devDependency, so `npm run build` puts `sass` on Hugo's `PATH`.
  This is Docsy's own setup, with no CI or Fallout wiring.
- Upgrade Docsy from v0.16.1-dev to **v0.18.1**. The repository moved to `github.com/docsy/docsy`. The submodule
  tracks Docsy's `release` branch. Breaking changes on our side: Font Awesome 7, jQuery dropped, and Dart Sass.
- Re-sync the `_partials/head.html` override with Docsy 0.18.1. Drop jQuery and its self-hosted copy, since nothing
  uses it any more. Keep self-hosted Lunr: Docsy 0.18.1 still loads it from unpkg, which the search requirement
  forbids.
- Make the project SCSS Dart Sass 2.0-ready (`@use`, `sass:color` instead of `darken()`), so only upstream
  readiness remains for `migrate-docs-to-dart-sass-2`.
- Renovate: enable the `git-submodules` manager for the Docsy theme. The required `Renovate full gate` also runs
  the Fallout `Docs` target, so no Renovate update that breaks the docs build can automerge.
- Update the "Hugo Extended" wording in the spec, the docs-site README, `Build.cs` and `docs.yml` comments.

## Capabilities
### New Capabilities
<!-- None. -->
### Modified Capabilities
- `documentation`: the toolchain is Hugo + Dart Sass (no longer "Hugo Extended"). A new requirement keeps the
  theme and the docs toolchain current, and gates their automated updates on the docs build.

## Impact
- **Files**: `docs-site/package.json` + lock, `.gitmodules` + the `docs-site/themes/docsy` gitlink,
  `docs-site/layouts/_partials/head.html`, `docs-site/static/js/jquery-3.7.1.min.js` (removed),
  `docs-site/assets/scss/*.scss`, `docs-site/README.md`, `renovate.json`, `.github/workflows/renovate-gate.yml`,
  comments in `build/Build.cs` and `.github/workflows/docs.yml`. No `src/` or `tests/` change.
- **Verification**: the Fallout `Docs` target, locally (`build.ps1 Docs`) and in the PR's `Build docs` check;
  visual check of the served site in light and dark themes (navbar, icons, landing cards, breadcrumbs, code
  blocks); offline search works with no CDN request; the .NET `Test` gate is unaffected.
- **Not covered**: Dart Sass 2.x (`migrate-docs-to-dart-sass-2`), replacing the `hugo-extended` npm package with
  Docsy's `@docsy/hugo-gh-installer` (not yet released in a Docsy version), and the Trivy/libc6 failure in
  `Publish image` (base-image digest, separate).
- **Owning agent**: AG-DOC. Resolves `fix-docs-build-dart-sass`.
