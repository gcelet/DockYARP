## MODIFIED Requirements

### Requirement: Current documentation toolchain
The documentation theme (Docsy) and the documentation toolchain SHALL be tracked by the project's dependency
automation, and an automated update to either SHALL be merged automatically only once every check on it has
passed, including the documentation build. When the theme declares a minimum Hugo version that the pinned Hugo
package does not provide yet, the site MAY be built below that minimum only if the build succeeds and the gap is
tracked by a backlog item.

#### Scenario: A theme release is proposed
- **WHEN** Docsy publishes a new release
- **THEN** the dependency automation proposes the theme update as a pull request

#### Scenario: A breaking toolchain update is not automerged
- **WHEN** an automated documentation dependency update makes the documentation build fail
- **THEN** it is not merged automatically

#### Scenario: The theme needs a newer Hugo than the packaged one
- **WHEN** the theme's minimum Hugo version is above the latest release of the pinned Hugo package
- **THEN** the documentation build succeeds with a compatibility warning, and a backlog item tracks closing the gap
