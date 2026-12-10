# Tasks

Each group is one spec and ends in one commit (D4). "Check" means: D3's scratch comparison against
`git show HEAD:<spec>` reports no missing requirement or scenario header and no drop in `SHALL`/`MUST` count, and
`openspec validate <capability> --type spec --strict` passes.

## 0. Setup (AG-DOC)

- [x] 0.1 Write the D3 comparison script in the scratchpad and run it on an untouched spec. Verify it reports
  "no loss" with identical counts.

## 1. proxy-routing — Purpose + 2 long requirements (AG-DOC)

- [x] 1.1 Write the `## Purpose` and shorten the 2 long requirements (D2). Verify with the check.

## 2. security — Purpose + 3 long requirements (AG-DOC)

- [x] 2.1 Write the `## Purpose` and shorten the 3 long requirements (D2). Verify with the check.

## 3. yarp-dynamic-config — Purpose + 5 long requirements (AG-DOC)

- [x] 3.1 Write the `## Purpose` and shorten the 5 long requirements (D2). Verify with the check.

## 4. docker-discovery — Purpose + 7 long requirements (AG-DOC)

- [x] 4.1 Write the `## Purpose` and shorten the 7 long requirements (D2). Verify with the check.

## 5. admin-api — Purpose + 8 long requirements (AG-DOC)

- [x] 5.1 Write the `## Purpose` and shorten the 8 long requirements (D2). Verify with the check.

## 6. documentation — 8 long requirements (AG-DOC)

- [x] 6.1 Shorten the 8 long requirements (D2); the Purpose is already real. Verify with the check.

## 7. deployment — Purpose + 10 long requirements (AG-DOC)

- [x] 7.1 Write the `## Purpose` and shorten the 10 long requirements (D2). Verify with the check.

## 8. tls-acme — Purpose + 18 long requirements (AG-DOC)

- [x] 8.1 Write the `## Purpose` and shorten the 18 long requirements (D2). Verify with the check.

## 9. Final verification (AG-DOC)

- [x] 9.1 Run `npx @fission-ai/openspec@latest validate --specs --strict` and verify 8 passed, 0 failed.

## Workflow follow-up

- One commit per spec group (user), in the order above.
- Last commit: move this change to `openspec/changes/archive/` (no spec sync, `skip_specs: true`) and remove
  `openspec/backlog/items/fix-openspec-strict-spec-warnings.md`. No `parity.md` row (internal item).
