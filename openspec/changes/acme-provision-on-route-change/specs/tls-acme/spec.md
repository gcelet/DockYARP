## ADDED Requirements

### Requirement: Provisioning follows route changes
The system SHALL run a certificate provisioning pass after the routing configuration changes, once a debounce window
(`Tls:ProvisioningDebounce`, default 5 s) has elapsed, so that a host declaring TLS metadata is provisioned without
waiting for the next `Tls:CheckInterval` tick. Changes within the window SHALL be coalesced into one pass. Passes SHALL
never overlap; a change during a pass SHALL cause exactly one follow-up pass. `CheckInterval` SHALL keep driving renewals.

#### Scenario: A new TLS host is provisioned after the debounce
- **WHEN** a container declaring `LETSENCRYPT_HOST` appears and its route is published
- **THEN** a certificate is requested for it after the debounce window, not at the next `CheckInterval` tick

#### Scenario: Hosts already running at startup are provisioned once discovered
- **WHEN** DockYarp starts with such containers already running and discovery publishes their routes
- **THEN** their certificates are requested without waiting for the next `CheckInterval` tick

#### Scenario: A burst of changes is coalesced
- **WHEN** several route changes happen within the debounce window
- **THEN** a single provisioning pass handles them

#### Scenario: A change during a pass causes exactly one follow-up pass
- **WHEN** one or more route changes arrive while a provisioning pass is running
- **THEN** passes do not overlap and exactly one follow-up pass runs after it

#### Scenario: Renewals still run on the timer
- **WHEN** no route change happens
- **THEN** provisioning and renewal passes still run every `CheckInterval`

### Requirement: Provisioning failure backoff
After a failed provisioning attempt for a host, the system SHALL NOT retry that host before a backoff delay that
starts at 1 minute and doubles with each consecutive failure, capped at 1 hour, whatever triggers the pass. A
successful provisioning SHALL reset the host's backoff.

#### Scenario: A failing host is not retried on every route change
- **WHEN** a host's provisioning has just failed and another route change triggers a pass within the backoff delay
- **THEN** no new ACME order is placed for that host in that pass

#### Scenario: A failing host is retried once the backoff has elapsed
- **WHEN** the backoff delay of a failing host has elapsed and a pass runs
- **THEN** provisioning of that host is attempted again

#### Scenario: The backoff grows and is capped
- **WHEN** a host keeps failing
- **THEN** each retry waits twice as long as the previous one, never more than 1 hour
