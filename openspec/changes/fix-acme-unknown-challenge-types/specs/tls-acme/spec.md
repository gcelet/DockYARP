## ADDED Requirements

### Requirement: ACME authorizations tolerate unknown challenge types
The system SHALL accept an ACME authorization that offers challenge types it does not support, including challenge
objects without a `token` field, and SHALL ignore those challenges instead of failing to read the authorization
(RFC 8555 §7.1.4, §8). Reading a challenge SHALL require only the fields every challenge object carries (`type`,
`url`).

#### Scenario: An unknown token-less challenge type is ignored
- **WHEN** an authorization offers an `http-01` challenge alongside a challenge type DockYarp does not know that has
  no `token` (e.g. `dns-persist-01`)
- **THEN** the authorization is read successfully and provisioning continues with the `http-01` challenge

### Requirement: ACME challenge selection by configured type
For a host's configured challenge type (`http-01` or `dns-01`), the system SHALL use the first offered challenge of
that type that carries a non-empty token. When none is offered, provisioning of that host SHALL fail with an error
naming the host, the wanted type and the offered types, without affecting other hosts.

#### Scenario: The configured challenge type is used among several offered types
- **WHEN** a host is configured for `dns-01` and the authorization offers `http-01`, `dns-01`, `tls-alpn-01` and an
  unknown type
- **THEN** the system uses the `dns-01` challenge and ignores the others

#### Scenario: The configured challenge type is not offered
- **WHEN** the authorization offers no usable challenge of the host's configured type
- **THEN** provisioning of that host fails with an error naming the host, the wanted type and the offered types,
  and the other hosts are still provisioned
