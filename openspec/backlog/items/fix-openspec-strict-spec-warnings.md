---
id: fix-openspec-strict-spec-warnings
capability: (all — spec hygiene, no runtime behavior)
agent: AG-DOC
tier: C-doc
priority: medium
nginx-proxy: (internal — OpenSpec tooling, no parity row)
provenance: 2026-12-10 archiving fix-acme-unknown-challenge-types — `openspec validate --all --strict` (CLI 2.3.0) failed on every main spec
status: proposed
---

## Why
`npx @fission-ai/openspec@latest validate --all --strict` now reports **0 passed, 8 failed**. Nothing is wrong in
the content: CLI 2.3.0 added two checks that only warn, and `--strict` turns warnings into failures. Every main spec
under `openspec/specs/` trips at least one of them, so the strict validation step of the change lifecycle (run on
archive) is red for reasons unrelated to the change being archived. That hides real problems.

New changes are not affected: a change delta still validates `--strict` (e.g. `fix-acme-unknown-challenge-types`).
CI does not run OpenSpec validation, so this is not a build break.

## Current state (CLI 2.3.0, 2026-12-10)

| Spec | Requirements > 500 chars | `## Purpose` still a placeholder |
|---|---|---|
| admin-api | 8 | yes |
| deployment | 10 | yes |
| docker-discovery | 7 | yes |
| documentation | 8 | no |
| proxy-routing | 2 | yes |
| security | 3 | yes |
| tls-acme | 18 | yes |
| yarp-dynamic-config | 5 | yes |

- **Placeholder Purpose**: `TBD - created by archiving change <id>. Update Purpose after archive.` The CLI says to
  edit the main spec directly: a `## Purpose` in a delta is read only when a capability is created.
- **Long requirements**: requirement statements longer than 500 characters. The check recommends moving examples and
  edge cases into scenarios, or splitting into requirements that each state one behavior.

## Proposed change (sketch)
- Write a real one-paragraph `## Purpose` for the 7 placeholder specs (edit `openspec/specs/<cap>/spec.md` directly,
  as the CLI recommends).
- Shorten the 61 long requirements: move enumerations, rationale and edge cases into `#### Scenario:` blocks or
  design notes; split a requirement only where it really states several behaviors. **No normative meaning may
  change** — every SHALL must survive, as a requirement or a scenario.
- Decide in propose whether this goes through OpenSpec deltas (MODIFIED/ADDED/REMOVED per capability, heavy but
  traceable) or as a direct spec-hygiene edit in a single commit (Purpose edits must be direct anyway). The second
  is likely right since no behavior changes, but it must be stated explicitly.
- Could be split per capability (tls-acme alone has 18) if one pass is too large.

## Acceptance criteria
- `openspec validate --all --strict` passes (0 failed).
- A side-by-side review shows no requirement or scenario was lost or changed in meaning.

## Notes / risks / references
- Risk: rewording specs can silently drop a constraint. Review diff by diff, not in bulk.
- If a future CLI version adds more warning rules, re-run the table above before starting.
