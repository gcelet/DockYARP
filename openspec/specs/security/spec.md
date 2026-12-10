# security Specification

## Purpose
Defines the request-level protections DockYarp applies before proxying: HTTP-to-HTTPS enforcement and certificate
trust policies, security response headers and HSTS, Basic Auth (labels and htpasswd files), client-certificate
enforcement, internal-only network access, and control of the `Server` header.
## Requirements
### Requirement: HTTPS enforcement
The system SHALL redirect an HTTP request to HTTPS when the matched route's TLS metadata selects a
redirecting HTTPS method (`redirect` or `nohttp`) **and** a certificate is available for the host,
preserving the host and path. The redirect target SHALL use the route's external HTTPS port
(`EXTERNAL_HTTPS_PORT`) when the route declares one, and otherwise the default HTTPS port. The redirect SHALL use
status 308 (method-preserving). A `noredirect` or `nohttps` method SHALL never redirect.

#### Scenario: HTTP redirected to HTTPS for an enforced host
- **WHEN** an HTTP request targets a host whose route selects `redirect` and a certificate is available for the host
- **THEN** the response redirects to the HTTPS URL for the same host and path

#### Scenario: Redirect uses the configured external HTTPS port
- **WHEN** an enforced host declares `EXTERNAL_HTTPS_PORT=8443` and an HTTP request is redirected
- **THEN** the redirect target is `https://<host>:8443/<path>`; a host with no `EXTERNAL_HTTPS_PORT` (or `443`)
  redirects to `https://<host>/<path>` with no explicit port

#### Scenario: No redirect when enforcement is off
- **WHEN** an HTTP request targets a host whose route selects `noredirect`
- **THEN** the request is served over HTTP without a redirect

#### Scenario: Non-GET request keeps its method on redirect
- **WHEN** a non-GET HTTP request (e.g. POST) is redirected to HTTPS for an enforced host
- **THEN** the redirect status is 308 and the client repeats the request with the same method

### Requirement: HTTP on missing certificate
By default a host with no available certificate SHALL be served over HTTP without a redirect. When
`Security:EnableHttpOnMissingCert` is `false`, a redirecting host SHALL be redirected even when no certificate is
available. A route's `ENABLE_HTTP_ON_MISSING_CERT` value MAY override this policy per host and SHALL take
precedence over the global default.

#### Scenario: No redirect until a certificate is available
- **WHEN** an HTTP request targets a host whose route selects `redirect` but no certificate is available yet
- **THEN** the request is served over HTTP without a redirect

#### Scenario: Redirect forced when HTTP-on-missing-cert is disabled
- **WHEN** `Security:EnableHttpOnMissingCert` is `false` and an HTTP request targets a redirecting host with no
  available certificate
- **THEN** the response redirects to the HTTPS URL

#### Scenario: Per-host HTTP-on-missing-cert override forces the redirect
- **WHEN** the global `Security:EnableHttpOnMissingCert` is `true` but a redirecting host declares
  `ENABLE_HTTP_ON_MISSING_CERT=false`, and no certificate is available for it
- **THEN** the response redirects to the HTTPS URL (the per-host value wins)

### Requirement: Untrusted default certificate
When `Security:TrustDefaultCert` is `false`, an HTTPS request to a host that has no real certificate SHALL be
refused with status 500 rather than served via the default certificate. A route's `TRUST_DEFAULT_CERT` value MAY
override this policy per host and SHALL take precedence over the global default.

#### Scenario: HTTPS refused for an untrusted default certificate
- **WHEN** `Security:TrustDefaultCert` is `false` and an HTTPS request targets a host that has no real certificate
- **THEN** the request is refused with status 500

#### Scenario: Per-host trust-default-cert override refuses HTTPS
- **WHEN** the global `Security:TrustDefaultCert` is `true` but a host declares `TRUST_DEFAULT_CERT=false`, and an
  HTTPS request targets it with no real certificate
- **THEN** the request is refused with status 500 (the per-host value wins)

### Requirement: Route Basic Auth
The system SHALL protect a route that carries Basic Auth credentials, rejecting requests with missing or
invalid credentials with 401 and a `WWW-Authenticate: Basic` challenge, and never logging credentials in
clear text.

#### Scenario: Missing credentials are rejected
- **WHEN** a request to a protected route has no valid `Authorization` header
- **THEN** the response status is 401 with a `WWW-Authenticate: Basic` header

#### Scenario: Valid credentials are accepted
- **WHEN** a request to a protected route presents the configured username and password
- **THEN** the request proceeds to the reverse proxy

#### Scenario: Unprotected route is not challenged
- **WHEN** a request targets a route without auth credentials
- **THEN** no authentication is required

### Requirement: Security headers
The system SHALL apply configurable security headers to proxied responses, including HSTS on HTTPS
responses and `X-Content-Type-Options`, `X-Frame-Options`, and `Referrer-Policy`.

#### Scenario: HSTS applied over HTTPS
- **WHEN** a response is served over HTTPS
- **THEN** it includes a `Strict-Transport-Security` header

#### Scenario: Baseline headers applied
- **WHEN** any response is produced
- **THEN** it includes `X-Content-Type-Options: nosniff`

### Requirement: HSTS preload and per-host override
The system SHALL support an HSTS `preload` directive on the global policy and a per-host HSTS override
carried on the route's TLS metadata: a per-host value replaces the emitted `Strict-Transport-Security`
header, and `off` suppresses HSTS for that host. HSTS is only emitted on HTTPS responses.

#### Scenario: Preload directive is emitted
- **WHEN** HSTS preload is enabled and an HTTPS response is produced
- **THEN** the `Strict-Transport-Security` header includes `preload`

#### Scenario: Per-host override suppresses HSTS
- **WHEN** an HTTPS response is produced for a host whose route sets HSTS to `off`
- **THEN** no `Strict-Transport-Security` header is emitted for that response

### Requirement: Reject HTTPS for a nohttps host
The system SHALL refuse an HTTPS request whose matched route selects the `nohttps` method, since that host
is served over HTTP only.

#### Scenario: HTTPS request to a nohttps host is refused
- **WHEN** an HTTPS request targets a host whose route selects `nohttps`
- **THEN** the response status is 404 and the request is not proxied

### Requirement: Client certificate enforcement
The system SHALL reject a request to a route that requires a client certificate when the connection's
verification outcome is not successful — no certificate was presented, the certificate does not chain to the
configured CA, or the certificate is revoked per the configured CRL — responding with 403. Routes with a
requirement of `optional` or `none` SHALL NOT be rejected for a missing, untrusted, or revoked client
certificate.

#### Scenario: Required route without a client certificate is rejected
- **WHEN** a request targets a route requiring a client certificate and the connection presents none
- **THEN** the response status is 403 and the request is not proxied

#### Scenario: Required route with a revoked client certificate is rejected
- **WHEN** a request targets a route requiring a client certificate and the connection presents one whose serial
  number is listed in the configured CRL
- **THEN** the response status is 403 and the request is not proxied

#### Scenario: Required route with a valid client certificate is served
- **WHEN** a request targets a route requiring a client certificate and the connection presents one that chains
  to the configured CA and is not revoked
- **THEN** the request continues through the pipeline

#### Scenario: Optional route is served despite an untrusted or revoked client certificate
- **WHEN** a request targets a route with an `optional` client-certificate requirement and the connection
  presents a certificate that does not chain to the configured CA, or is revoked
- **THEN** the request continues through the pipeline (not rejected)

#### Scenario: Route without a requirement is served
- **WHEN** a request targets a route with no client-certificate requirement and presents none
- **THEN** the request continues through the pipeline

### Requirement: Single route resolution per request
The request pipeline SHALL resolve the matched route at most once per request and reuse that result across
the middlewares that need it, rather than resolving it independently in each. The shared result SHALL be
stable for the lifetime of the request.

#### Scenario: The resolved route is cached for the request
- **WHEN** the route has been resolved for a request and the routing store subsequently changes
- **THEN** the same request continues to observe the route resolved on first access

### Requirement: Server response header control
The system SHALL suppress the `Server` response header by default, and SHALL emit a configured value instead
when one is provided, so it does not disclose the underlying server technology.

#### Scenario: Server header suppressed by default
- **WHEN** a response is returned and no `Server` header value is configured
- **THEN** the response contains no `Server` header

#### Scenario: Configured Server header value
- **WHEN** a `Server` header value is configured
- **AND** a response is returned
- **THEN** the response `Server` header equals the configured value

### Requirement: Internal-only network access
The system SHALL allow a route to be restricted to internal client networks (`NETWORK_ACCESS=internal`): it SHALL
return 403 when the client IP is outside the configured internal ranges and SHALL serve the request otherwise.
The ranges SHALL be configurable, defaulting to the common private ranges. The client IP SHALL be the direct
connection address; an address that cannot be determined SHALL be treated as external. Other routes SHALL be
unaffected.

#### Scenario: External client is denied
- **WHEN** a route is marked internal-only and a request arrives from a client IP outside the configured
  internal ranges
- **THEN** the response is 403 and the request is not proxied

#### Scenario: Internal client is served
- **WHEN** a route is marked internal-only and a request arrives from a client IP within the configured
  internal ranges
- **THEN** the request is allowed to proceed

#### Scenario: Custom internal ranges
- **WHEN** the internal ranges are customized in configuration and a request's client IP falls within the
  customized set
- **THEN** the request is allowed, and a client IP outside that set is denied

#### Scenario: Non-internal route is unaffected
- **WHEN** a route is not marked internal-only
- **THEN** requests from any client IP are allowed regardless of the internal ranges

### Requirement: File-based Basic Auth (htpasswd)
The system SHALL support Basic Auth credentials loaded from mounted Apache htpasswd files, in addition to label
credentials. A file named for a host SHALL protect that host; one named for a host and a path SHALL protect only
that path. The system SHALL verify bcrypt, apr1, and SHA1 (`{SHA}`) hashes and SHALL reject unrecognized hash
formats. A request matching a label credential or any htpasswd entry SHALL be authorized; a route with neither
SHALL remain open. Credentials SHALL NOT be logged.

#### Scenario: htpasswd protects a host
- **WHEN** an htpasswd file exists for a host and a request arrives without valid credentials
- **THEN** the response is 401 with a `WWW-Authenticate: Basic` challenge, and a request presenting a valid
  htpasswd user is allowed

#### Scenario: Multiple htpasswd users
- **WHEN** an htpasswd file lists several users
- **THEN** any of those users' valid credentials authorize the request

#### Scenario: Path-scoped htpasswd
- **WHEN** an htpasswd file is scoped to a specific path
- **THEN** only requests to that path require those credentials

#### Scenario: Supported hash formats
- **WHEN** an htpasswd entry uses a bcrypt, apr1, or SHA1 hash and a request presents the matching password
- **THEN** the credential is accepted; an entry with an unrecognized hash format never authorizes a request

#### Scenario: Label and file credentials combined
- **WHEN** a route has both a label credential and an htpasswd file
- **THEN** a request matching either source is authorized

### Requirement: htpasswd files are reloaded without a restart
The system SHALL periodically reload the htpasswd files from the configured directory so that added, edited, or
removed files take effect without restarting DockYarp. The reload interval SHALL be configurable. A file that
cannot be read during a reload (for example, mid-write) SHALL be skipped for that cycle without failing the
reload.

#### Scenario: Edited htpasswd file takes effect
- **WHEN** an htpasswd file's credentials change while DockYarp is running
- **THEN** subsequent requests are validated against the updated credentials within the reload interval

#### Scenario: Removed htpasswd file drops protection
- **WHEN** an htpasswd file is removed while DockYarp is running
- **THEN** that route's htpasswd protection is dropped within the reload interval

### Requirement: Per-host Server header (SERVER_TOKENS)
The system SHALL recognize a per-container `SERVER_TOKENS` value (environment variable or label, with the
environment variable taking precedence). When a host declares `SERVER_TOKENS=off` (or an empty value), the
system SHALL NOT emit the `Server` response header for that host, overriding any globally-configured `Server`
value. Any other value, or no value, SHALL leave the global `Server` behavior unchanged for the host.

#### Scenario: Per-host off suppresses the Server header
- **WHEN** a global `Server` header value is configured and a host declares `SERVER_TOKENS=off`
- **THEN** responses for that host carry no `Server` header, while other hosts still emit the global value

#### Scenario: No per-host value keeps the global behavior
- **WHEN** a host declares no `SERVER_TOKENS`
- **THEN** the global `Server` header behavior applies to that host

