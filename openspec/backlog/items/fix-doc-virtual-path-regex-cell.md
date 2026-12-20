---
id: fix-doc-virtual-path-regex-cell
capability: documentation
agent: AG-DOC
tier: C-doc
priority: low
status: backlog
nginx-proxy: (internal finding — docs rendering defect, no parity row)
provenance: 2026-12-20, visual check of fix-docs-build-dart-sass (also on the live site)
---

## Why
The `VIRTUAL_PATH` row of the Configuration page's Routing table renders broken: the `|` inside the regex
example `` `~^/(a|b)/` `` is read as a GFM table cell separator, so the Purpose cell is cut after `(a`, the rest
spills into the Example cell (`` b)/`). Empty = all paths. ``), and the real example `/api` is dropped. Readers lose
both the regex syntax and the example for the most-used routing label.

## DockYarp today
- `docs-site/content/en/docs/configuration.md:25`: the only broken cell on the site (checked in the built HTML:
  no other `<td>` holds an unrendered backtick).
- `docs/labels-reference.md:16` describes `VIRTUAL_PATH` as a "path prefix" only, without the `~`-prefixed regex
  form the site documents. AGENTS.md asks to keep it in sync with the site.

## Proposed change (sketch)
- Escape the pipe (`(a\|b)`), which GFM tables accept inside code spans. Otherwise use an example without
  alternation.
- Align `docs/labels-reference.md`'s `VIRTUAL_PATH` row with the site, checking the regex form against the label
  parser.

## Acceptance criteria (→ scenarios)
- **WHEN** the Configuration page is rendered **THEN** the `VIRTUAL_PATH` row has three intact cells showing the
  regex example and `/api`.
- **WHEN** a reader checks `docs/labels-reference.md` **THEN** `VIRTUAL_PATH` documents both the prefix and the
  `~` regex forms.

## Notes / risks / references
- Doc fix fulfilling an existing requirement: likely no spec delta, single commit.
- Quick guard: no `<td>` containing a raw backtick in `docs-site/public` after a build.
