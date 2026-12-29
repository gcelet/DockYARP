---
id: gate-edge-publish-on-image-scan
capability: deployment
agent: AG-DEP
tier: C-ops
priority: medium
status: backlog
nginx-proxy: (internal finding — CI, no parity row)
provenance: 2026-12-29, re-checked in `.github/workflows/image.yml`
---

## Why
The image is pushed first and scanned afterwards. When Trivy finds a High or Critical vulnerability the workflow
turns red, but the vulnerable image is already public under `edge`.

## DockYarp today
- `publish-edge`: `DockerPublish --edge` pushes the tags, then Trivy scans `:edge`. `publish-release` has the same
  order, `latest` included.
- Spec `deployment`, "Supply-chain security scanning", only asks for a scan of every *published* image.

## Proposed change (sketch)
Scan before the public tags move. Options for the design: build and scan locally per platform then push, or push by
digest or under a temporary tag, scan, then promote. Build and publish logic stays in the Fallout build; check
`base-image-refresh.yml` and the image pruning workflow too. Decide whether releases are covered (recommended).

## Acceptance criteria (→ scenarios)
- **WHEN** the scan finds a non-allowlisted High or Critical vulnerability **THEN** `edge` still points to the
  previous image.
- **WHEN** the scan passes **THEN** `edge` points to exactly the scanned image, on every platform.
