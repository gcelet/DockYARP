# Design

## Context

The `Dockerfile` copies the whole context, then runs `build.sh Publish`. The `Publish` target depends on
`GenerateVersionDetails` only and publishes `src/DockYarp.App` with its own project graph: no test project, no
solution-wide restore. No project under `src` refers to a file outside `src`.

## Goals / Non-Goals

**Goals:** a build context limited to what the image needs, that does not drift as the repository grows.

**Non-Goals:** cleaning `.fallout/temp` itself, reordering the `Dockerfile` for better layer caching, changing the
published image.

## Decisions

### D1 — Allow-list rather than more exclusions
`*` followed by `!` entries. Adding the missing exclusions would fix today's list only. The two approaches fail
differently: a forgotten exclusion is silent and slow, a forgotten inclusion breaks the image build at once.

### D2 — What is let in
`src`, `build`, `build.sh`, `.fallout/parameters.json` (marks the repository root for Fallout),
`.config/dotnet-tools.json`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`
(analyzer severities: without it the build stage would apply different rules than a local build) and
`DockYarp.slnx`. `tests` is left out because `Publish` does not build it.

### D3 — No automated size check
With an allow-list the context can only grow through `src` and `build`. A size threshold in CI would add a build
step for a risk that no longer exists.

## Risks / Trade-offs

- [A future root-level input is forgotten] → The image build fails, in E2E and in the CI gate, before publishing.
  `.editorconfig` is the exception that could go unnoticed, hence its explicit entry and comment.
- [Another Dockerfile uses the same context] → There is none; the E2E backends use the SDK's container support.
