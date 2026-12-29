## 1. Theme upgrade (AG-DOC)
- [x] 1.1 Move the `docs-site/themes/docsy` submodule to v0.19.0 (`0d749f8`)
- [x] 1.2 Re-sync `docs-site/layouts/_partials/head.html` from Docsy 0.19.0, keeping only the self-hosted Lunr
      change; update its header comment (v0.19.0)
- [x] 1.3 Go through the 0.19 upgrade guide for our site: page `description` fields, project SCSS, menus
- [x] 1.4 `docs-site/README.md`: update the Docsy version; grep `docs-site/`, `README.md` and `docs/` for leftovers

## 2. Verify (AG-DOC)
- [x] 2.1 `build.ps1 Docs` green from a clean `node_modules` and theme `node_modules`; the Hugo minimum-version
      warning is the only new one
- [x] 2.2 Served site, light and dark: navbar, landing page, breadcrumbs (home link, `›`, top-level pages, WCAG AA
      contrast), sidebar, code blocks
- [x] 2.3 Offline search returns results, with no CDN request
- [x] 2.4 `openspec validate upgrade-docsy-0-19 --strict`

## 3. After merge
- [ ] 3.1 Renovate PR #96 is closed as superseded; the site is redeployed
