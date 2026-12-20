## 1. Toolchain (AG-DOC)
- [x] 1.1 Add `sass-embedded` (`^1.109.0`, latest 1.x) to `docs-site/package.json` devDependencies; refresh
      `package-lock.json` with `npm install`
- [x] 1.2 `.gitmodules`: URL `https://github.com/docsy/docsy.git`, `branch = release`; `git submodule sync`;
      move `docs-site/themes/docsy` to v0.18.1 (`9cb7b33d`)

## 2. Theme overrides (AG-DOC)
- [x] 2.1 Re-sync `docs-site/layouts/_partials/head.html` from Docsy 0.18.1's `head.html`, keeping only the
      self-hosted Lunr change; update its header comment (v0.18.1)
- [x] 2.2 Remove `docs-site/static/js/jquery-3.7.1.min.js` (no remaining reference)
- [x] 2.3 `_styles_project.scss`: `darken()` → `color.adjust(…, $lightness: …)` with `@use "sass:color"`; no other
      Dart Sass 2.0-removed feature left in project SCSS

## 3. Dependency automation (AG-DEP)
- [x] 3.1 `renovate.json`: enable `git-submodules`; group the Docsy submodule with the docs tooling
- [x] 3.2 `renovate-gate.yml` (required check): run `./build.sh Release Docs` with Node + submodules, job name
      unchanged, so a Renovate update that breaks the docs build cannot automerge

## 4. Wording (AG-DOC)
- [x] 4.1 "Hugo Extended" → "Hugo + Dart Sass" in `docs-site/README.md`, the `build/Build.cs` `Docs` comments and
      `.github/workflows/docs.yml`; grep `docs-site/`, `README.md` and `docs/` for leftovers

## 5. Verify (AG-DOC)
- [x] 5.1 `build.ps1 Docs` green from a clean `node_modules` / theme `node_modules`
- [x] 5.2 Serve the site: light + dark themes, navbar logo/favicons, Font Awesome icons, landing cards,
      breadcrumbs, code blocks; offline search returns results with no CDN request (jQuery/Lunr)
- [x] 5.3 `openspec validate fix-docs-build-dart-sass --strict`; .NET `Test` gate unaffected (no code change)
