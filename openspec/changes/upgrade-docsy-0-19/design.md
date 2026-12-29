## Context
The docs site overrides Docsy's `_partials/head.html` for one reason: loading Lunr from the site instead of a CDN.
The copy is from 0.18.1 and calls `partialCached "td/root-page.html" site`, which 0.19 removed. In CI, PR #96 fails
on that call; Hugo's `Module "docsy/theme" is not compatible with this Hugo version: Min 0.173.1` is only a warning.

## Goals / Non-Goals
**Goals:** a green docs build on Docsy 0.19.0, with no regression in search, theming or navigation.

**Non-Goals:** changing how Hugo is installed, moving to Node 26, adopting docs-homed sites, any content change.

## Decisions

### D1 — Re-sync the override instead of patching one call
Between 0.18.1 and 0.19.0 upstream's `head.html` changes by one line: the call becomes `site.Home`. We start again
from the 0.19.0 file and re-apply the Lunr change, so the "faithful copy" header stays true.

### D2 — Stay on `hugo-extended` for now
On 2026-12-29 npm has no `hugo-extended` above 0.172.2, while Docsy wants 0.173.1. Alternatives:
- `@docsy/hugo-gh-installer`, Docsy's own replacement: needs Node 26, so CI and local setups change as well.
- Staying on Docsy 0.18.1 until the package catches up: leaves PR #96 red for an unknown time.

The minimum was raised for Hugo's security fixes. Our build only processes this repository's own content and the
result is a static site, so the exposure is low. If the build or the rendering proves broken on 0.172.2, we stop and
take the installer route instead of working around the theme.

### D3 — Other Docsy 0.19 upgrade actions
| Upgrade note | Applies to us? |
|---|---|
| Docs-homed / doc-rooted sites, `permalinks` rules, `toc_root` | No: the home page is not `type: docs` |
| `toc_hide` also hides pages from lists | No page sets it |
| Breadcrumb partial or stylesheet override | None; we take the new look and check contrast |
| `module.hugoVersion.min` in the site config | Not set |
| `description` only under `params`, or with relative links | To check on our pages |

## Risks / Trade-offs
- [Docsy 0.19 uses a Hugo feature missing in 0.172.2] → full local build and visual pass before commit; see D2.
- [New breadcrumb colors fail WCAG AA with our palette] → checked in both themes; fixed in project SCSS if needed.
- [The Hugo warning becomes permanent] → tracked by its own backlog item, visible on every docs build.
