# Proposal

## Why

`.dockerignore` lists what to exclude and has not changed since the image was introduced in July, while the
repository kept growing. A local image build now sends about 700 MB to Docker, of which the image needs less than
2 MB: 600 MB come from Fallout's temp folder (`.fallout/temp`, including a downloaded .NET SDK) and 84 MB from the
documentation site. During an E2E run, sending it took 138 seconds.

## What Changes

- `.dockerignore` becomes an allow-list: everything is excluded, then only the inputs of the build stage are let
  back in. A folder added to the repository later stays out by default, which removes the cause of the drift.
- `certs` folders are excluded at every level: running the application from its project folder creates private keys
  there.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `deployment`: new requirement on the content of the image build context.

## Impact

- **Files**: `.dockerignore`, `docs/deployment.md`. No source, `Dockerfile`, or workflow change.
- **Image**: same published content.
- **Maintenance**: a new input of the build stage (for example a root-level MSBuild file) must be added to the list.
