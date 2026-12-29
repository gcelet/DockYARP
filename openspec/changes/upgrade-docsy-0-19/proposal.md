## Why
Docsy 0.19.0 (2026-12-26) removed the partial `td/root-page.html`. Our project copy of `_partials/head.html` still
calls it, so Renovate PR #96, which moves the theme to 0.19.0, fails the documentation build and cannot merge on
its own.

## What Changes
- Upgrade the Docsy submodule from v0.18.1 to **v0.19.0**.
- Re-sync the `_partials/head.html` override with Docsy 0.19.0, keeping self-hosted Lunr as its only difference.
- Accept Docsy's new breadcrumbs: they start with a home link, use a `›` divider and also show on top-level pages.
- Keep the `hugo-extended` npm package although its latest release (0.172.2) is below the 0.173.1 minimum that
  Docsy 0.19 declares. The build logs a warning; closing the gap is tracked by the backlog item
  `align-docs-hugo-with-docsy-minimum`.
- Update the Docsy version mentioned in `docs-site/README.md`.

## Capabilities
### New Capabilities
<!-- None. -->
### Modified Capabilities
- `documentation`: "Current documentation toolchain" now says what happens when the theme asks for a newer Hugo than
  the packaged one.

## Impact
- **Files**: the `docs-site/themes/docsy` gitlink, `docs-site/layouts/_partials/head.html`, `docs-site/README.md`.
  No `src/` or `tests/` change.
- **Verification**: the Fallout `Docs` target, and a visual check in light and dark themes.
- **Not covered**: another Hugo installer or Node 26 (`align-docs-hugo-with-docsy-minimum`), the npm install-script
  approval (`fix-docs-npm-install-script-approval`), Dart Sass 2 (`migrate-docs-to-dart-sass-2`).
- **Owning agent**: AG-DOC. Resolves `upgrade-docsy-0-19`; supersedes Renovate PR #96.
