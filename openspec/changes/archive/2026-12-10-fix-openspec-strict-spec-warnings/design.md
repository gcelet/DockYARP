# Design

## Context

See `proposal.md` for the why. State measured on 2026-12-10 with CLI 2.3.0 (`validate --specs --strict`):

| Spec | Long requirements | Placeholder Purpose |
|---|---|---|
| admin-api | 8 | yes |
| deployment | 10 | yes |
| docker-discovery | 7 | yes |
| documentation | 8 | no |
| proxy-routing | 2 | yes |
| security | 3 | yes |
| tls-acme | 18 | yes |
| yarp-dynamic-config | 5 | yes |

The 500-character limit applies to the description: the text between `### Requirement:` and the first
`#### Scenario:`.

## Goals / Non-Goals

**Goals:**
- Strict validation passes with zero warnings on every main spec.
- The rewording can be checked mechanically for lost content, not only by reading it.

**Non-Goals:**
- Rewriting requirements for style, merging or renaming them, or fixing content that is out of date. A gap found
  while editing becomes its own backlog item.
- Changing the CLI configuration or turning the warnings off.

## Decisions

### D1 — Direct edit, not OpenSpec deltas
The specs are edited in place, and the change carries `skip_specs: true`.
- *Alternative*: one MODIFIED block per long requirement (61 blocks, each copying the whole requirement) plus ADDED
  blocks, synced by `/opsx:archive`. Rejected: it doubles the diff size, and the review would compare a delta against
  a main spec instead of reading a plain before/after diff. Nothing changes in meaning, so the change-delta
  machinery buys nothing. The `## Purpose` edits must be direct anyway: the CLI ignores `## Purpose` in a delta for
  an existing capability.
- Lifecycle consequence: no spec delta means no archive sync. The change folder is moved to the archive and the
  backlog item removed in the last commit of the PR.

### D2 — How to shorten a description
In order of preference:
1. Keep in the description one sentence stating the behavior the header names, with its `SHALL`.
2. Move lists of values, defaults, examples, and edge cases into `#### Scenario:` blocks of the same requirement,
   in WHEN/THEN form. A detail an existing scenario already covers is not duplicated: it is simply dropped from the
   description.
3. Move rationale ("so that…", "because…") to the end of a scenario or remove it. Rationale is not normative. If it
   is genuinely useful context, a one-line note after the description is fine as long as the description stays
   under 500.
4. Split into an extra `### Requirement:` only when the description states a second, independent behavior. The new
   requirement gets a descriptive header and at least one scenario.

Existing requirement headers and scenario headers are never renamed or removed. Archived changes and code
comments refer to them.

### D3 — Mechanical "nothing lost" check per spec
Before committing a spec, a scratch script compares it with `git show HEAD:<spec>`:
- every `### Requirement:` header from before is still present (new ones may be added);
- every `#### Scenario:` header from before is still present;
- the number of `SHALL`/`MUST` occurrences did not decrease;
- `openspec validate <capability> --type spec --strict` passes.
The script stays in the scratchpad, it is not committed: it is a review aid, not a lasting tool. A human
side-by-side read of the diff remains the final check.

### D4 — One commit per spec
Each spec is one commit, `:memo: docs(specs): fix strict warnings in <capability>`, with a body listing the
requirements that were shortened or split. Order: smallest first (proxy-routing, security, yarp-dynamic-config,
docker-discovery, admin-api, documentation, deployment, tls-acme), so the method is settled on small specs before
tls-acme's 18. The last commit also archives the change and removes the backlog item.

## Risks / Trade-offs

- [Rewording silently weakens a constraint, e.g. "SHALL" becomes descriptive prose in a scenario] → D3's SHALL
  count. Scenarios use THEN lines with explicit outcomes, and the diff is reviewed spec by spec.
- [A future CLI version adds new warning rules] → Re-run the measurement before starting. Out of scope beyond that.
- [Large PR] → Eight small commits instead of one; each can be reviewed on its own.
