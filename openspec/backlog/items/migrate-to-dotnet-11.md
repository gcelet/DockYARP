---
id: migrate-to-dotnet-11
capability: deployment
agent: AG-DEP
tier: B-runtime
priority: medium
status: backlog
nginx-proxy: (internal finding — runtime upgrade, no parity row)
provenance: 2026-12-11 CI review — Renovate PRs #33 (dotnet monorepo v11) and #50 (Mvc.Testing v11) cannot automerge
---

## Why
Renovate keeps two major .NET 11 PRs open that can never pass on their own, so they fall out of the Renovate
automerge exemption and need a real change:
- **#33** bumps the Dockerfile `sdk`/`aspnet` images and the `Microsoft.Extensions.*` packages to 11. Its Full
  gate fails in the Docker build stage: the Fallout build project (`build/_build.csproj`, `net10.0`) cannot start
  on an SDK 11 image that only carries the 11.0 runtime (`exit 150`, "Framework 'Microsoft.NETCore.App' 10.0.0
  not found").
- **#50** bumps `Microsoft.AspNetCore.Mvc.Testing` to 11.0.1, which only supports `net11.0` →
  `NU1202` on `DockYarp.IntegrationTests` (CI, CodeQL and Full gate red).

Both are deliberately deferred until the solution itself targets .NET 11.

## DockYarp today
- Every project (`src/*`, `tests/*`, `build/_build.csproj`) targets `net10.0`; `global.json` pins SDK `10.0.100`.
- `Directory.Packages.props` holds `Microsoft.Extensions.*` at 10.0.x and `Mvc.Testing` at 10.0.16.
- `Dockerfile` builds on `mcr.microsoft.com/dotnet/sdk:10.0` and runs on `aspnet:10.0-noble-chiseled` (digest-pinned).

## Proposed change (sketch)
One coordinated change, landed as a single PR that supersedes #33 and #50:
- `TargetFramework` → `net11.0` everywhere, including `build/_build.csproj` (Fallout must support net11 — check
  first), `global.json` → SDK 11.
- `Dockerfile` build/runtime images → 11 (digest-pinned), `Microsoft.Extensions.*` / `Mvc.Testing` → 11.x.
- Fix whatever the 6 analyzers and the new SDK raise (warnings are errors), re-measure the AOT/trim warning count
  against `docs/aot-readiness.md`.
- Update the runtime version wherever the docs site and README mention it.

## Decision (2026-12-11)
DockYarp follows the **latest .NET major, STS or LTS alike** — nobody consumes DockYarp's internal code, so LTS
buys nothing. The migration is **not** done on release day: it waits until the ecosystem DockYarp depends on
(YARP, Aspire, the 6 analyzers, Fallout, OpenTelemetry, Testcontainers…) supports the new major.

## Acceptance criteria (→ scenarios)
- **WHEN** the solution is built with the .NET 11 SDK **THEN** `build.sh Test` and `build.sh E2E` are green and no
  project still targets `net10.0`.
- **WHEN** the image is built **THEN** both stages use .NET 11 images and Trivy passes.
- **WHEN** the change is merged **THEN** Renovate PRs #33 and #50 are closed as superseded.

## Notes / risks / references
- Before starting: check that every dependency above has a release supporting .NET 11.
- AOT/trim baseline must not regress (`docs/aot-readiness.md`).
