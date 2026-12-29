# Deployment delta

## ADDED Requirements

### Requirement: Minimal image build context
The Docker build context SHALL contain only the inputs of the image's build stage, declared as an allow-list, so
that build caches, the documentation site, test projects, and local certificates never enter it.

#### Scenario: Building from a used working copy
- **WHEN** the image is built from a working copy that holds build caches and an installed documentation site
- **THEN** the transferred build context is under 10 MB

#### Scenario: A new top-level folder
- **WHEN** a folder is added at the root of the repository
- **THEN** it does not enter the build context unless it is added to the allow-list

#### Scenario: Local private keys
- **WHEN** the application has been run from its project folder and has created a `certs` folder there
- **THEN** that folder does not enter the build context
