# admin-api Specification

## Purpose
Defines DockYarp's admin and observability surface: the opt-in, host-isolated, API-key-protected admin API,
metrics and access logging, health and certificate reporting, and the read-only admin dashboard with its
explicitly opt-in certificate actions.

## Requirements

### Requirement: Read-only admin endpoints
The system SHALL expose read-only endpoints `/api/routes`, `/api/clusters`, `/api/certs`, and
`/api/health` returning the current state as JSON, and SHALL NOT expose secrets such as Basic Auth
passwords.

#### Scenario: Routes endpoint returns active configuration
- **WHEN** an authorized client issues `GET /api/routes`
- **THEN** the response is the current active routing configuration as JSON

#### Scenario: Health endpoint reports status
- **WHEN** an authorized client issues `GET /api/health`
- **THEN** the response reports overall system health status

#### Scenario: Secrets are not exposed
- **WHEN** an authorized client reads `/api/routes` for a route protected by Basic Auth
- **THEN** the response indicates the route requires auth but does not include the password

### Requirement: Admin API protection
The system SHALL protect the admin API with an API key supplied in a request header, rejecting requests
with a missing or invalid key with 401.

#### Scenario: Unauthorized request is rejected
- **WHEN** a request to an admin endpoint lacks a valid API key
- **THEN** the response status is 401 and no state is returned

#### Scenario: Authorized request succeeds
- **WHEN** a request presents the configured API key
- **THEN** the endpoint returns its data

### Requirement: Observability
The system SHALL emit structured logs and expose a metrics endpoint (`/metrics`) in Prometheus format with
operational metrics such as the number of active routes and clusters.

#### Scenario: Metrics endpoint is scrapable
- **WHEN** a client issues `GET /metrics`
- **THEN** the response is a Prometheus exposition a scraper can parse

### Requirement: Certificate reporting
The `/api/certs` endpoint SHALL return the certificates currently in the certificate store (host and
expiry), without exposing private keys.

#### Scenario: Stored certificates are listed
- **WHEN** a certificate for `app.local` is in the store and an authorized client issues `GET /api/certs`
- **THEN** the response includes `app.local` with its expiry and no private key material

#### Scenario: Empty store returns an empty list
- **WHEN** no certificates are stored
- **THEN** `GET /api/certs` returns an empty list

### Requirement: Real health reporting
The `/api/health` endpoint SHALL report a status derived from real signals — Docker discovery connectivity
(when enabled), stored certificate count, and active route/cluster counts — and SHALL degrade the overall
status when a monitored dependency is unavailable.

#### Scenario: Healthy when dependencies are up
- **WHEN** discovery is connected (or disabled) and the store is populated
- **THEN** `GET /api/health` reports a healthy status with the real counts

#### Scenario: Degraded when a dependency is down
- **WHEN** Docker discovery is enabled but cannot reach the daemon
- **THEN** `GET /api/health` reports a degraded/unhealthy status

### Requirement: Access logging
The system SHALL emit a structured access-log entry (client address, method, host, path, status, elapsed time)
for each handled request, unless access logging is disabled or the request is excluded as defined by the
access-log exclusion rules. The system SHALL support an operator-defined field selection (`AccessLog:Fields`) from
a fixed catalog: when configured, each entry SHALL contain exactly those fields in the configured order; otherwise
the default fields SHALL be emitted unchanged.

#### Scenario: Request is logged
- **WHEN** access logging is enabled and a request is handled
- **THEN** a structured access-log entry with the client address, method, path, response status, and elapsed time
  is emitted

#### Scenario: Logging can be disabled
- **WHEN** access logging is disabled
- **THEN** no access-log entry is emitted for a handled request

#### Scenario: Infrastructure paths are excluded
- **WHEN** a request is served by DockYarp's own Prometheus scrape endpoint (`/metrics`)
- **THEN** no access-log entry is emitted for it

#### Scenario: Custom field selection is honored
- **WHEN** `AccessLog:Fields` lists a specific set of fields
- **THEN** each access-log entry contains exactly those fields, in the configured order

#### Scenario: Default fields when unconfigured
- **WHEN** no `AccessLog:Fields` is configured
- **THEN** the default access-log fields are emitted unchanged

#### Scenario: The default entry carries the client address
- **WHEN** no `AccessLog:Fields` is configured and a client `203.0.113.7` sends a request
- **THEN** the entry starts with `203.0.113.7` and carries it as the structured `RemoteIp` value

### Requirement: Access-log exclusions
Whether a request is logged SHALL depend on what served it, not on its path alone: DockYarp's own Prometheus
scrape endpoint SHALL NOT be logged, and a request proxied to a backend SHALL be logged whatever its path.
`AccessLog:ExcludedPathPrefixes` SHALL default to no prefix, and the prefixes an operator configures SHALL be
the complete exclusion list.

#### Scenario: A backend's /api traffic is logged
- **WHEN** a request for `/api/login` on a backend host is proxied and the backend answers `401`
- **THEN** an access-log entry is emitted for it, with status `401`

#### Scenario: A backend's /metrics path is logged
- **WHEN** `AdminApi:Host` is set and a request for `/metrics` on another host is proxied to a backend
- **THEN** an access-log entry is emitted for it

#### Scenario: Admin API calls are logged
- **WHEN** a request reaches an admin API endpoint, with or without a valid API key
- **THEN** an access-log entry is emitted for it, so rejected API keys are visible

#### Scenario: Configured prefixes are the whole list
- **WHEN** an operator sets `AccessLog__ExcludedPathPrefixes__0=/static`
- **THEN** requests under `/static` are not logged, and requests under `/api` are logged

### Requirement: Access-log client address
The access log's `RemoteIp` field SHALL write an IPv4-mapped IPv6 client address as plain IPv4, and SHALL write
any other address unchanged.

#### Scenario: IPv4 client on a dual-stack listener
- **WHEN** an IPv4 client `203.0.113.7` connects and Kestrel reports `::ffff:203.0.113.7`
- **THEN** the `RemoteIp` field is `203.0.113.7`

#### Scenario: IPv6 client
- **WHEN** an IPv6 client `2001:db8::7` connects
- **THEN** the `RemoteIp` field is `2001:db8::7`

### Requirement: Access-log serving application fields
The access-log field catalog SHALL include the route, the cluster, and the destination address that served a
proxied request (`RouteId`, `ClusterId`, `Destination`). `RouteId` and `ClusterId` SHALL be empty when the request
did not reach a proxy route, and `Destination` SHALL be empty when no destination was selected.

#### Scenario: A proxied request names its application
- **WHEN** `AccessLog:Fields` includes `ClusterId` and `Destination` and a request is proxied
- **THEN** the entry carries the cluster id and the address of the destination the request was sent to

#### Scenario: A request DockYarp answers itself
- **WHEN** `AccessLog:Fields` includes `RouteId`, `ClusterId`, and `Destination` and DockYarp answers the request
  itself (for example a redirect to HTTPS)
- **THEN** those fields are empty

### Requirement: Access-log rendered message for custom fields
When `AccessLog:Fields` is configured, the access-log entry's message SHALL be the rendered `key=value` line, so
a structured formatter (for example the JSON console formatter) shows that line, not a type name.

#### Scenario: JSON formatter shows the rendered message
- **WHEN** `AccessLog:Fields` is set and the console logger uses the JSON formatter
- **THEN** the entry's `Message` is the rendered `key=value` line, `State` carries each selected field, and no
  value anywhere in the entry is a .NET type name

### Requirement: Access-log control-character escaping
Every request-derived value written to the access log SHALL have its control characters (Unicode category `Cc`)
replaced by a `\xNN` escape, in the default entry and in every selectable field, so one request always yields one
log line and cannot inject terminal control sequences.

#### Scenario: An encoded newline in the path is escaped
- **WHEN** a client requests `/a%0Ab` and Kestrel decodes the path to `/a` + LF + `b`
- **THEN** the logged path is `/a\x0Ab` and the entry is a single line

#### Scenario: Other control characters are escaped
- **WHEN** a request-derived value contains a carriage return or an escape character (`%0D`, `%1B`)
- **THEN** they are logged as `\x0D` and `\x1B`

#### Scenario: Ordinary values are unchanged
- **WHEN** a request-derived value contains no control character and no sensitive query parameter
- **THEN** it is logged exactly as received

### Requirement: Configuration resolution endpoint
The admin API SHALL expose an authenticated endpoint that resolves a host and path to the effective
configuration, using the same route resolution as the request pipeline. The response SHALL include the matched
route, its transforms, TLS metadata, security policy, and target cluster, as sanitized JSON (no secrets). The
endpoint SHALL be protected by the admin API key like the other admin endpoints.

#### Scenario: Resolve returns the effective configuration
- **WHEN** an authenticated operator requests `/api/resolve` for a host and path that match a route
- **THEN** the response is JSON describing the matched route, transforms, TLS, security, and cluster

#### Scenario: No matching route
- **WHEN** an authenticated operator resolves a host/path that matches no route
- **THEN** the response indicates no match (404)

#### Scenario: Unauthenticated resolve is rejected
- **WHEN** the resolve endpoint is requested without a valid API key
- **THEN** the request is rejected with 401

### Requirement: Admin surface enable switch
The system SHALL support an `AdminApi:Surface` enum (`Disabled` by default, `Api`, `ApiAndDashboard`) as the
single control for what the admin surface exposes. When `Disabled`, `/api/*`, `/metrics`, and `/dashboard` SHALL
NOT be intercepted (they fall through to reverse proxying). When `Api`, the admin API and `/metrics` SHALL respond
and `/dashboard` SHALL NOT be served. When `ApiAndDashboard`, all three SHALL respond. No other combination
SHALL be representable.

#### Scenario: Disabled by default, no interception
- **WHEN** `AdminApi:Surface` is left at its default (`Disabled`)
- **THEN** `/api/*`, `/metrics`, and `/dashboard` are not mapped, and a backend proxied through DockYARP that
  owns a route at one of those paths is served normally on every host

#### Scenario: Enabling the API only
- **WHEN** `AdminApi:Surface` is `Api`
- **THEN** the JSON admin API and `/metrics` respond as configured, and `/dashboard` is not served

#### Scenario: Enabling the API and the dashboard
- **WHEN** `AdminApi:Surface` is `ApiAndDashboard`
- **THEN** the JSON admin API, `/metrics`, and `/dashboard` all respond as configured

### Requirement: Admin endpoint host isolation
The system SHALL support scoping the admin endpoints (`/api/*` and `/metrics`) to a dedicated host via
`AdminApi:Host`: when set, they SHALL respond only to requests whose `Host` matches it, and on every other host
those paths SHALL fall through to normal reverse proxying, so a backend's own admin path is not shadowed. When
`AdminApi:Surface` is not `Disabled`, `AdminApi:Host` SHALL be required: the application SHALL fail to start (a
configuration validation error) if it is unset or empty.

#### Scenario: Admin paths on other hosts are proxied, not shadowed
- **WHEN** `AdminApi:Host` is set and a request for a different host targets an admin path (e.g. `/api/health`)
- **THEN** the admin endpoint does not handle it, and the request is proxied (or falls to the default response) —
  not answered with the admin `401`

#### Scenario: Admin paths served on the admin host
- **WHEN** a request for the configured admin host targets an admin path
- **THEN** the admin endpoint handles it, behind the API-key protection

#### Scenario: Unset host keeps all-hosts behavior
- **WHEN** `AdminApi:Host` is unset and `AdminApi:Surface` is `Disabled` (its default)
- **THEN** the admin endpoints are not mapped at all — the "all hosts" question does not arise, since the
  surface itself is off (see "Admin surface enable switch")

#### Scenario: Enabling without a host fails fast at startup
- **WHEN** `AdminApi:Surface` is `Api` or `ApiAndDashboard` and `AdminApi:Host` is unset or empty
- **THEN** the application fails to start with a configuration validation error, rather than mapping the admin
  surface on every host

### Requirement: Read-only admin dashboard
The system SHALL provide a server-rendered, read-only HTML dashboard at `/dashboard`, scoped to `AdminApi:Host`
the same way as the admin API and `/metrics`. The dashboard SHALL render its data from the same sources the
admin API uses, without any browser request to `/api/*`, so no admin API key is ever present in the HTML or
JavaScript delivered to the client. Whether it is served is one of `AdminApi:Surface`'s states
(`ApiAndDashboard` only), with no separate toggle.

#### Scenario: Dashboard shows current resources and status
- **WHEN** an operator opens `/dashboard` on the admin host
- **THEN** they see the current routes and clusters, the certificate inventory with expiry, and the overall
  health/discovery status, refreshing without a manual page reload

#### Scenario: No admin API key reaches the browser
- **WHEN** the dashboard page is loaded, including on refresh
- **THEN** no admin API key or other credential is present anywhere in the delivered HTML or JavaScript

#### Scenario: Dashboard follows admin host isolation
- **WHEN** `AdminApi:Host` is set
- **THEN** `/dashboard` responds only on that host; on any other host it falls through to normal proxying, the
  same way `/api/*` already does

#### Scenario: No fabricated per-resource health
- **WHEN** the resources table lists a route or destination
- **THEN** it does not display a per-resource health indicator unless the underlying admin data actually
  carries one — the dashboard does not invent a signal that does not exist

#### Scenario: The dashboard can be disabled
- **WHEN** `AdminApi:Surface` is `Api` (the API without the dashboard)
- **THEN** `/dashboard` is not served (no route mapped, no dashboard-specific services registered), while the
  JSON admin API and `/metrics` continue to behave as configured

### Requirement: Dashboard delivery constraints
The dashboard SHALL NOT carry application-level authentication; its protection is `AdminApi:Host` not being
internet-exposed (the setting a non-`Disabled` `AdminApi:Surface` requires, see "Admin endpoint host isolation").
The dashboard SHALL ship with no external CDN dependency and no JavaScript framework.

#### Scenario: Dashboard is self-contained and login-free
- **WHEN** the dashboard is served on the admin host
- **THEN** it renders without a login step and its page references no external CDN resource and no JavaScript
  framework

### Requirement: Dashboard mutating actions are explicit opt-in exceptions
The dashboard SHALL be read-only except for two narrow, explicitly opt-in exceptions: certificate format
conversion (see "Certificate format conversion from the dashboard") and certificate revocation (see "Certificate
revocation from the dashboard"). No other mutating action exists or is implied.

#### Scenario: No mutating action without the opt-ins
- **WHEN** neither `AdminApi:AllowCertificateConversion` nor `AdminApi:AllowCertificateRevocation` is enabled
- **THEN** the dashboard offers and honors no action that changes any state

### Requirement: Certificate download from the dashboard
The system SHALL support downloading a stored certificate's public material (`{host}.crt`, leaf plus chain) and
private key (`{host}.key`) from the dashboard, gated by `AdminApi:AllowCertificateDownload` (default `false`).
When `false`, no download route SHALL be mapped and no download link SHALL be rendered. When `true`, the routes
SHALL be reachable only under `AdminApi:Host` and SHALL NOT require the admin API key in the browser. A host with no stored certificate SHALL return 404.

#### Scenario: Disabled by default, nothing exposed
- **WHEN** `AdminApi:AllowCertificateDownload` is left at its default (`false`)
- **THEN** no certificate download route responds, and `/dashboard`'s certificate table shows no download link

#### Scenario: Downloading the public certificate
- **WHEN** `AdminApi:AllowCertificateDownload` is `true` and an operator downloads a stored certificate for a
  known host
- **THEN** they receive `{host}.crt` as a PEM file attachment containing the leaf and any chain certificates

#### Scenario: Downloading the private key
- **WHEN** `AdminApi:AllowCertificateDownload` is `true` and an operator downloads the private key for a known
  host
- **THEN** they receive `{host}.key` as a PEM file attachment

#### Scenario: Download follows the dashboard's host isolation
- **WHEN** `AdminApi:AllowCertificateDownload` is `true` and `AdminApi:Host` is set
- **THEN** the download routes respond only on the admin host, the same way `/dashboard` itself does

#### Scenario: Download never requires the admin API key in the browser
- **WHEN** an operator downloads a certificate or private key from the dashboard
- **THEN** the request succeeds without any admin API key being present in the page, a cookie, or a header the
  browser had to be given

#### Scenario: Unknown host returns 404
- **WHEN** a download is requested for a host with no stored certificate
- **THEN** the response is 404, not a server error or an empty/malformed file

### Requirement: Certificate format conversion from the dashboard
The system SHALL support converting a stored `.pfx`-backed certificate into the `{host}.crt`/`{host}.key` PEM
pair from the dashboard, gated by `AdminApi:AllowCertificateConversion` (default `false`). It SHALL NOT
re-provision, renew, or change the served certificate. When `false`, no conversion action SHALL be available.
When `true`, it SHALL be offered only for `.pfx`-backed hosts; a PEM host SHALL NOT show it. The action SHALL be
an anti-forgery protected POST.

#### Scenario: Disabled by default, no action available
- **WHEN** `AdminApi:AllowCertificateConversion` is left at its default (`false`)
- **THEN** no conversion action is available for any host, whether or not it is `.pfx`-backed

#### Scenario: Converting a legacy PFX-backed certificate
- **WHEN** `AdminApi:AllowCertificateConversion` is `true` and an operator triggers conversion for a
  `.pfx`-backed host
- **THEN** that host's certificate is rewritten as `{host}.crt`/`{host}.key`, the stale `.pfx` file is removed,
  and the same certificate (same thumbprint) continues to be served for that host afterward

#### Scenario: No action offered for an already-PEM host
- **WHEN** a host's certificate is already backed by `{host}.crt`/`{host}.key`
- **THEN** no conversion action is offered for it, whether or not `AllowCertificateConversion` is `true`

#### Scenario: The conversion action is not exploitable via a forged link
- **WHEN** a request attempts to trigger the conversion action without a valid anti-forgery token (as a
  same-origin form submission from the dashboard page would carry)
- **THEN** the request is rejected, not honored

### Requirement: Private key re-encryption from the dashboard
The system SHALL support rewriting a stored certificate's private key under the currently configured
`Tls:PrivateKeyEncryptionPassphrase` from the dashboard, gated by `AdminApi:AllowCertificateConversion`. It
SHALL NOT re-provision, renew, or change the served certificate. The
action SHALL be offered for every stored host whenever the passphrase is configured (first-time encryption or a
rotated passphrase), never gated per host. The action SHALL be an anti-forgery protected POST.

#### Scenario: Not available when no passphrase is configured
- **WHEN** `Tls:PrivateKeyEncryptionPassphrase` is unset
- **THEN** no re-encryption action is available for any host

#### Scenario: Available for every host once a passphrase is configured
- **WHEN** `Tls:PrivateKeyEncryptionPassphrase` is set and `AdminApi:AllowCertificateConversion` is `true`
- **THEN** the re-encryption action is offered for every stored host, regardless of whether that host's key is
  currently plain or already encrypted

#### Scenario: Re-encrypting a previously-plain key
- **WHEN** an operator triggers re-encryption for a host whose `{host}.key` is currently plain PEM
- **THEN** `{host}.key` becomes an `ENCRYPTED PRIVATE KEY` PEM under the current passphrase, and the same
  certificate continues to be served for that host afterward

#### Scenario: Re-encrypting after a passphrase rotation
- **WHEN** an operator triggers re-encryption for a host whose `{host}.key` is encrypted with a previous
  passphrase
- **THEN** `{host}.key` is rewritten encrypted under the current passphrase

#### Scenario: The re-encryption action is not exploitable via a forged link
- **WHEN** a request attempts to trigger the re-encryption action without a valid anti-forgery token
- **THEN** the request is rejected, not honored

### Requirement: Re-encryption need indicator
The dashboard SHALL indicate, per host, whether that host's key still needs re-encryption (loaded plain, or via
the previous-passphrase fallback, rather than under the current passphrase). This signal SHALL come from what
the loader determined while decrypting the key at startup, not from a fresh decryption attempt for display.

#### Scenario: A host still needing re-encryption is indicated
- **WHEN** `Tls:PrivateKeyEncryptionPassphrase` is configured and a host's `{host}.key` was loaded plain, or via
  `Tls:PreviousPrivateKeyEncryptionPassphrase`'s fallback, rather than the current passphrase
- **THEN** the dashboard indicates that host still needs re-encryption

#### Scenario: A host already on the current passphrase is not indicated
- **WHEN** `Tls:PrivateKeyEncryptionPassphrase` is configured and a host's `{host}.key` was loaded already
  encrypted with that same current passphrase
- **THEN** the dashboard does not indicate that host as needing re-encryption

#### Scenario: A PFX-backed host is never indicated
- **WHEN** a host's certificate is currently backed by a `.pfx` file rather than a PEM pair
- **THEN** the dashboard does not indicate that host as needing re-encryption, regardless of whether
  `Tls:PrivateKeyEncryptionPassphrase` is configured — converting it to PEM already applies the current
  passphrase

#### Scenario: The indication clears once the action is applied
- **WHEN** an operator triggers re-encryption for a host previously indicated as needing it
- **THEN** the dashboard no longer indicates that host as needing re-encryption

### Requirement: Certificate revocation from the dashboard
The system SHALL support revoking a stored certificate via ACME from the dashboard, gated by
`AdminApi:AllowCertificateRevocation` (default `false`), independent of `AdminApi:AllowCertificateConversion`.
On success, the certificate SHALL be removed from the store, so it is re-provisioned with a fresh private key on
the next provisioning pass instead of being served. When `false`, no revocation action SHALL be available
(rendered or honored). The action SHALL be an anti-forgery protected POST.

#### Scenario: Disabled by default, no action available
- **WHEN** `AdminApi:AllowCertificateRevocation` is left at its default (`false`)
- **THEN** no revocation action is available for any host

#### Scenario: Revoking a stored certificate
- **WHEN** `AdminApi:AllowCertificateRevocation` is `true` and an operator triggers revocation for a host with
  a stored certificate
- **THEN** the certificate is revoked via ACME and removed from the store, so the host has no certificate
  until the next reconcile pass provisions a new one

#### Scenario: Gated independently of certificate conversion
- **WHEN** `AdminApi:AllowCertificateConversion` is `true` but `AdminApi:AllowCertificateRevocation` is left at
  its default (`false`)
- **THEN** the conversion/re-encryption actions remain available but no revocation action is available

#### Scenario: The revocation action is not exploitable via a forged link
- **WHEN** a request attempts to trigger the revocation action without a valid anti-forgery token (as a
  same-origin form submission from the dashboard page would carry)
- **THEN** the request is rejected, not honored

### Requirement: No query-string credentials in the default logs
With the shipped logging configuration, the system SHALL NOT write a request's query string to any log, whether the
request is proxied, fails to reach its backend, or is answered by DockYarp itself. Forwarding errors SHALL still be
logged.

#### Scenario: A proxied request with an API key
- **WHEN** a request with `?apikey=secret` is proxied with the default configuration
- **THEN** `secret` appears in no log line

#### Scenario: The backend cannot be reached
- **WHEN** a request with `?apikey=secret` is routed to a backend that refuses the connection
- **THEN** the forwarding error is logged and `secret` appears in no log line

#### Scenario: The default level is made more verbose
- **WHEN** the operator sets `Logging__LogLevel__Default=Debug` and a request with `?apikey=secret` is proxied
- **THEN** `secret` appears in no log line

### Requirement: Access-log query masking
In the access log's `Query` and `Referer` fields, the system SHALL replace the value of each sensitive query
parameter with `***` and SHALL keep its name and every other parameter unchanged. A parameter SHALL be sensitive when
its percent-decoded name equals, ignoring case, a built-in credential name or a name configured in
`AccessLog:MaskedQueryParameters`. Configured names SHALL add to the built-in ones.

#### Scenario: A built-in name is masked in the query
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?page=2&ApiKey=secret&sort=asc`
- **THEN** the field is `?page=2&ApiKey=***&sort=asc`

#### Scenario: The referrer is masked
- **WHEN** `AccessLog:Fields` includes `Referer` and the header is `https://app.example.com/a?access_token=secret&b=1`
- **THEN** the field is `https://app.example.com/a?access_token=***&b=1`

#### Scenario: An encoded name is masked
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?%61pikey=secret`
- **THEN** the field is `?%61pikey=***`

#### Scenario: A name that only contains a built-in name is kept
- **WHEN** `AccessLog:Fields` includes `Query` and a request has `?tokenizer=bert`
- **THEN** the field is `?tokenizer=bert`

#### Scenario: A configured name is added to the built-in ones
- **WHEN** the operator sets `AccessLog__MaskedQueryParameters__0=code` and a request has `?code=abc&token=def`
- **THEN** the `Query` field is `?code=***&token=***`

### Requirement: Clusters without endpoints are visible
The admin API and the dashboard SHALL list a host whose cluster has no endpoint like any other. `/api/clusters` SHALL
report an empty endpoint list for it, and the dashboard SHALL state in words that no container is available.

#### Scenario: Host whose container is starting
- **WHEN** the only container of a host is `starting` and an operator opens the dashboard
- **THEN** the host is listed and its endpoint cell says that no container is available
