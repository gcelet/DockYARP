# Proposal

## Why

`openspec validate --specs --strict` fails on all 8 main specs (0 passed, 8 failed). OpenSpec CLI 2.3.0 added two
warnings, and `--strict` turns warnings into failures: 7 specs still carry the archive placeholder
`TBD - created by archiving change … Update Purpose after archive.` as `## Purpose`, and 61 requirement descriptions
are longer than 500 characters. Nothing is wrong with the behavior, but the strict validation that every archive
runs is permanently red, so it can no longer flag a real problem.

## What Changes

- Write a real one-paragraph `## Purpose` for `admin-api`, `deployment`, `docker-discovery`, `proxy-routing`,
  `security`, `tls-acme`, and `yarp-dynamic-config` (`documentation` already has one).
- Shorten the 61 long requirement descriptions to 500 characters or fewer. Each description keeps the one behavior
  its header names. Enumerations, examples, edge cases, and rationale move into `#### Scenario:` blocks of the same
  requirement. Where a description really states several behaviors, the extra behavior becomes its own
  `### Requirement:` with its own scenarios.
- **No normative change**: every `SHALL`/`MUST` survives, as a requirement or as a scenario. Every existing
  requirement header and scenario is kept.
- The main specs are edited directly, without OpenSpec deltas (`skip_specs: true`): no behavior changes, and the CLI
  requires direct edits for `## Purpose` anyway. See `design.md`.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

_None._ No requirement changes in meaning. The edits are editorial and applied directly to `openspec/specs/*/spec.md`.

## Impact

- **Files**: the 8 `openspec/specs/<capability>/spec.md` files. No code, test, or docs-site change.
- **Process**: one commit per spec in a single PR (merged with rebase), so each spec's rewording can be reviewed on
  its own.
- **Outcome**: `openspec validate --specs --strict` passes again, so a future warning is visible as soon as it
  appears.
