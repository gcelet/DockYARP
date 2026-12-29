---
id: fix-docs-search-box-light-contrast
capability: documentation
agent: AG-DOC
tier: C-ops
priority: medium
status: backlog
nginx-proxy: (internal finding — docs site, no parity row)
provenance: 2026-12-29, visual check of upgrade-docsy-0-19 (already present with Docsy 0.18.1)
---

## Why
In the light theme both search boxes are nearly unreadable, for the placeholder and for the typed text. The spec
(`documentation`, "Self-hosted fonts and accessible theming") asks for WCAG AA in both themes.

## DockYarp today
`docs-site/assets/scss/_styles_project.scss` styles `.td-search__input` for a dark background only:
- **Navbar** (always dark): Docsy's more specific rule wins, giving dark slate text on the dark navbar.
- **Sidebar** (white in the light theme): our rule wins, giving white text on white; only the icon is visible.

The dark theme is fine.

## Proposed change (sketch)
Style each box for its own background: light text in the navbar in both themes, theme-dependent text and border in
the sidebar. Check specificity against Docsy's `.td-navbar` search rules.

## Acceptance criteria (→ scenarios)
- **WHEN** the site is viewed in light or dark mode **THEN** placeholder, typed text and icon of both search boxes
  meet WCAG AA contrast.
