---
id: trim-docker-build-context
capability: deployment
agent: AG-DEP
tier: C-ops
priority: medium
status: proposed
nginx-proxy: (internal finding — local build, no parity row)
provenance: 2026-12-29, an E2E run whose image build spent 138 s sending 722 MB to Docker
---

## Why
`.dockerignore` lists what to exclude and has not changed since the image was introduced (2026-07-21), while the
repository kept growing. Every new folder enters the build context unless someone remembers to add it. Local image
builds (`E2E`, `DockerImage`) are slow for no benefit; CI starts from a clean checkout and is mostly unaffected.

## DockYarp today
Measured in a working copy, about 690 MB would be sent, of which the image needs less than 2 MB:

| Path | Size | Why it is there |
|---|---|---|
| `.fallout/temp` | 600 MB | build logs and a Linux .NET SDK (`dotnet-unix`) downloaded by `build.sh` |
| `docs-site/themes`, `node_modules`, `public`, `resources` | 84 MB | documentation site, not part of the image |

`.claude`, `.agents`, `.vscode`, `examples` and other small folders are sent too.

## Proposed change (sketch)
- Prefer an allow-list: exclude everything, then re-include what the build stage needs (`src`, `build`, `build.sh`,
  `.fallout/parameters.json`, `.config`, `global.json`, `Directory.*.props`, `DockYarp.slnx`, `.editorconfig`,
  the `tests` projects if the solution restore needs them). A new folder is then excluded by default, which fixes
  the cause and not only today's list.
- Alternative: add the missing exclusions, with a check that fails above a size threshold.
- Verify that a build fails clearly when a needed file is missing from the list, and that the image is unchanged.

## Acceptance criteria (→ scenarios)
- **WHEN** the image is built from a working copy with build caches and an installed docs site **THEN** the build
  context stays under 10 MB.
- **WHEN** a new top-level folder is added to the repository **THEN** it does not enter the build context by default.
- **WHEN** the image is built **THEN** its published content is the same as before the change, and the E2E gate passes.
