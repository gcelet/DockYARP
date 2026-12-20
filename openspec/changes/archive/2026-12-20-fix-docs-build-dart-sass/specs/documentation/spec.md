## MODIFIED Requirements

### Requirement: Documentation site scaffold
The project SHALL provide a Hugo + Docsy documentation site under `docs-site/`, isolated from the .NET build and
carrying the DockYARP brand identity. The site SHALL define navigable sections (at least Getting Started,
Configuration, Architecture, Deployment, Contributing) and SHALL render correctly in both light and dark themes.

#### Scenario: Site builds from the repository content
- **WHEN** the site is built with Hugo and Dart Sass (Docsy resolved, dependencies installed)
- **THEN** a complete static site is generated from `docs-site/` with a working navigation and section hierarchy

#### Scenario: Both themes are supported
- **WHEN** the site is viewed in light or in dark mode
- **THEN** it renders with the DockYARP palette and readable contrast in either theme

### Requirement: Continuous documentation build and publish
The documentation site SHALL be built **reproducibly** — with a pinned Hugo and Dart Sass toolchain and no ambient
dependency — via a dedicated build target, and SHALL be published to a static host (GitHub Pages by default) by CI:
a build check on every pull request, and a build-and-publish on every push to the default development branch. The
documentation build SHALL be isolated from the application build so the two do not cross-contaminate.

#### Scenario: Reproducible local/CI build
- **WHEN** the documentation build target runs
- **THEN** it installs the pinned Hugo and Dart Sass toolchain and produces a complete static site, with no
  reliance on an ambiently-installed Hugo or Sass

#### Scenario: Published on push to the development branch
- **WHEN** a commit that changes the documentation is pushed to the default development branch
- **THEN** CI builds the site and publishes it to GitHub Pages

#### Scenario: Build check on a pull request
- **WHEN** a pull request changes the documentation
- **THEN** CI builds the site (without publishing) and fails the check if the build fails

## ADDED Requirements

### Requirement: Current documentation toolchain
The documentation theme (Docsy) and the documentation toolchain SHALL be tracked by the project's dependency
automation, and an automated update to either SHALL be merged automatically only once every check on it has
passed, including the documentation build.

#### Scenario: A theme release is proposed
- **WHEN** Docsy publishes a new release
- **THEN** the dependency automation proposes the theme update as a pull request

#### Scenario: A breaking toolchain update is not automerged
- **WHEN** an automated documentation dependency update makes the documentation build fail
- **THEN** it is not merged automatically
