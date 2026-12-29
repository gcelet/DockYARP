# yarp-dynamic-config Specification

## Purpose
Defines how DockYarp's routing model is turned into live YARP configuration and how requests are forwarded:
load balancing, health checks and failover, forwarded headers, transforms, per-cluster and per-route tuning
(timeouts, limits, compression, gRPC), configuration overrides, and session affinity.

## Requirements

### Requirement: Live YARP configuration provider
The system SHALL implement a YARP `IProxyConfigProvider` backed by the `proxy-routing` snapshot store and
SHALL trigger a YARP configuration reload when the snapshot version changes, without restarting the process.

#### Scenario: Snapshot change reloads YARP
- **WHEN** the proxy-routing snapshot version increases after a container change
- **THEN** YARP applies the new routes/clusters without a process restart

### Requirement: Model to YARP mapping
The system SHALL map internal clusters, endpoints, and routes to YARP `ClusterConfig` and `RouteConfig`
objects, preserving host/path matching and cluster membership.

#### Scenario: Route and cluster are proxied
- **WHEN** the active snapshot contains a route for `app.local` targeting a cluster with one endpoint
- **THEN** a request to `app.local` is proxied to that endpoint

### Requirement: Per-cluster load balancing
The system SHALL support YARP's built-in load-balancing policies, configurable per cluster via `DOCKYARP_LB`:
round-robin (default), least-requests, power-of-two-choices, random, and first-alphabetical. An unrecognized
`DOCKYARP_LB` value SHALL fall back to round-robin and SHALL be reported as a warning.

#### Scenario: Round-robin distributes requests
- **WHEN** a cluster has two healthy endpoints and round-robin is configured
- **THEN** consecutive requests alternate between the two endpoints

#### Scenario: A built-in policy is selected
- **WHEN** a container sets `DOCKYARP_LB=power-of-two-choices`
- **THEN** its cluster uses YARP's power-of-two-choices policy

#### Scenario: Unknown policy falls back with a warning
- **WHEN** a container sets an unrecognized `DOCKYARP_LB` value
- **THEN** the cluster uses round-robin and a warning is reported

### Requirement: Backend health checks
The system SHALL support YARP active and passive health checks per cluster so unhealthy endpoints are not
selected. Passive health SHALL be on for every cluster, whatever its source: a destination whose connection
cannot be established SHALL be excluded from selection for 10 seconds, then become selectable again. When every
destination of a cluster is excluded, the system SHALL keep routing to all of them rather than refuse the request.

#### Scenario: Unhealthy endpoint is excluded
- **WHEN** an endpoint fails its health check
- **THEN** the load balancer stops routing new requests to that endpoint until it recovers

#### Scenario: Destination refusing connections leaves rotation
- **WHEN** a Docker-discovered cluster has two destinations and a request to one of them fails because the connection is refused
- **THEN** new requests to that cluster go only to the other destination for the next 10 seconds

#### Scenario: Excluded destination is retried after the reactivation period
- **WHEN** a destination was excluded after a connection failure and 10 seconds have elapsed
- **THEN** it is selectable again, and receives traffic again if it now accepts connections

#### Scenario: All destinations excluded
- **WHEN** every destination of a cluster has been excluded after connection failures
- **THEN** requests are still forwarded to the cluster's destinations instead of being rejected with `503`

#### Scenario: Backend error responses do not exclude a destination
- **WHEN** a destination accepts the connection and answers with a `5xx` status
- **THEN** the response is returned to the client and the destination stays selectable

### Requirement: Forwarded headers
The system SHALL set `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host`, `X-Forwarded-Port`,
`X-Real-IP`, `X-Forwarded-Ssl`, and `X-Original-URI` on proxied requests, and SHALL forward an appropriate `Host`
header. `X-Forwarded-Ssl` SHALL mirror the effective `X-Forwarded-Proto` (`on` for HTTPS, else `off`, respecting
downstream-proxy trust); `X-Original-URI` SHALL always be the real original URI (path base + path + query),
replacing any client-supplied value.

#### Scenario: Forwarded headers reach the backend
- **WHEN** a request is proxied to a backend
- **THEN** the backend receives `X-Forwarded-For`, `X-Forwarded-Proto`, `X-Forwarded-Host`, and `X-Real-IP` reflecting the client and edge

#### Scenario: SSL and original-URI headers reach the backend
- **WHEN** a request is proxied to a backend
- **THEN** the backend receives `X-Forwarded-Ssl` (`on`/`off` matching the forwarded proto) and `X-Original-URI`
  carrying the original request path and query

### Requirement: Client-certificate verification headers
For a route with a `required` or `optional` client-certificate requirement, the system SHALL forward the client
certificate's verification outcome as `X-SSL-Client-Verify` (`SUCCESS`, `FAILED`, or `NONE`), and SHALL forward
`X-SSL-Client-S-DN` (subject) and `X-SSL-Client-I-DN` (issuer) only alongside `SUCCESS`. For a route with no
client-certificate requirement, no `X-SSL-Client-*` header SHALL reach the backend. The system SHALL always strip
client-supplied `X-SSL-Client-*` headers first.

#### Scenario: Verified client certificate is forwarded
- **WHEN** a request is proxied over a connection carrying a verified client certificate on a `required` or
  `optional` route
- **THEN** the backend receives `X-SSL-Client-Verify: SUCCESS` with the certificate's subject and issuer

#### Scenario: Untrusted or revoked client certificate is reported as FAILED
- **WHEN** a request is proxied over a connection carrying a client certificate that does not chain to the
  configured CA, or is revoked, on an `optional` route
- **THEN** the backend receives `X-SSL-Client-Verify: FAILED` with no subject/issuer headers, and the request is
  not rejected

#### Scenario: Missing client certificate is reported as NONE
- **WHEN** a request is proxied over a connection with no client certificate on an `optional` route
- **THEN** the backend receives `X-SSL-Client-Verify: NONE` with no subject/issuer headers

#### Scenario: Route without a client-certificate requirement gets no SSL-client headers
- **WHEN** a request is proxied to a route with no client-certificate requirement
- **THEN** the backend receives no `X-SSL-Client-*` header

#### Scenario: Client-supplied client-cert headers are stripped
- **WHEN** a client sends its own `X-SSL-Client-Verify`/`X-SSL-Client-S-DN` header
- **THEN** those headers are stripped from the proxied request before any DockYarp-set value is applied

### Requirement: Downstream proxy trust
The system SHALL provide a configurable trust setting that determines whether client-supplied
`X-Forwarded-*` headers are preserved/appended (trusted) or replaced with the connection's own scheme,
host, and port (untrusted).

#### Scenario: Untrusted mode overrides client headers
- **WHEN** downstream proxy trust is disabled and a client sends its own `X-Forwarded-Proto`
- **THEN** the proxied request's forwarded values reflect the actual connection, not the client-supplied header

#### Scenario: Trusted mode preserves upstream headers
- **WHEN** downstream proxy trust is enabled and a trusted upstream sets `X-Forwarded-For`
- **THEN** the proxied request appends to, rather than discards, the existing forwarded chain

### Requirement: Path rewrite transform
When a route defines a path-remove-prefix transform, the system SHALL strip that prefix from the request path
before forwarding to the backend. When a route also defines a path-add-prefix (an arbitrary `VIRTUAL_DEST`
destination), the system SHALL prepend that prefix after stripping, rewriting the matched prefix to the
destination. A destination of `/` (or empty) keeps the pure strip behavior. Routes without a transform SHALL
forward the original path.

#### Scenario: Prefix stripped before forwarding
- **WHEN** a route for `app.local` with path prefix `/api` sets a path-remove-prefix of `/api` and a request targets `/api/orders`
- **THEN** the backend receives the request path `/orders`

#### Scenario: Prefix rewritten to a destination
- **WHEN** a route with path prefix `/api` sets a path-remove-prefix of `/api` and a path-add-prefix of `/v2`, and a request targets `/api/orders`
- **THEN** the backend receives the request path `/v2/orders`

#### Scenario: No transform forwards the original path
- **WHEN** a route defines no path transform and a request targets `/api/orders`
- **THEN** the backend receives `/api/orders` unchanged

### Requirement: Default response for unmatched requests
The system SHALL return a configurable default response for requests that match no route and no default
host — for example a status code (`404`, `503`) or a redirect — instead of a bare not-found.

#### Scenario: Configured default status
- **WHEN** the default response is configured as `503` and a request matches no route
- **THEN** the response status is 503

#### Scenario: Default is 404 when unset
- **WHEN** no default response is configured and a request matches no route
- **THEN** the response status is 404

### Requirement: Route priority ordering
The system SHALL map a route's priority to YARP's route order so that a higher priority takes precedence
(YARP treats a lower order as higher precedence); a priority of `0` leaves the route at YARP's default
order.

#### Scenario: Higher priority yields higher precedence
- **WHEN** a route has priority `5`
- **THEN** the mapped YARP route order is `-5` (higher precedence than a priority-`0` route)

#### Scenario: Default priority keeps the default order
- **WHEN** a route has priority `0`
- **THEN** the mapped YARP route leaves the order unset

### Requirement: Cluster request timeout
When a cluster defines a request timeout, the system SHALL apply it as the YARP activity timeout for that
cluster's outgoing requests; clusters without one keep the default.

#### Scenario: Cluster timeout maps to YARP
- **WHEN** a cluster defines a request timeout of 30 seconds
- **THEN** the mapped YARP cluster's activity timeout is 30 seconds

### Requirement: Per-cluster backend connection limit
When a cluster defines a maximum number of backend connections (`DOCKYARP_MAX_CONNECTIONS`), the system SHALL
apply it as the YARP cluster's `HttpClientConfig.MaxConnectionsPerServer`; a cluster without one keeps YARP's
default backend connection pooling. An invalid (non-positive) value SHALL be ignored with a warning, leaving
the default.

#### Scenario: Connection limit maps to YARP
- **WHEN** a cluster defines `DOCKYARP_MAX_CONNECTIONS=64`
- **THEN** the mapped YARP cluster's `HttpClientConfig.MaxConnectionsPerServer` is 64

#### Scenario: No limit leaves pooling unchanged
- **WHEN** a cluster defines no `DOCKYARP_MAX_CONNECTIONS`
- **THEN** the mapped YARP cluster has no `HttpClient` override and uses YARP's default pooling

#### Scenario: Invalid value is ignored
- **WHEN** a cluster defines `DOCKYARP_MAX_CONNECTIONS=0` or a non-numeric value
- **THEN** the value is ignored, a warning is reported, and the cluster keeps YARP's default pooling

### Requirement: Per-route request body-size limit
The system SHALL apply the effective body-size limit (the route's own, else the global one) to every request that
matches a route, before it is proxied. When the request declares a `Content-Length` that exceeds the limit, the
system SHALL reject it with 413 **before proxying** (without opening a backend connection); an over-limit body sent
without a declared `Content-Length` SHALL still be rejected during the read.

#### Scenario: Body-size limit is applied
- **WHEN** a request matches a route with a maximum request body size
- **THEN** the request's maximum body size is set to that limit before proxying

#### Scenario: No limit leaves the request unchanged
- **WHEN** a request matches no route, so it has no effective limit
- **THEN** the request's maximum body size is left unchanged

#### Scenario: Declared oversized body is rejected before proxying
- **WHEN** a request declares a `Content-Length` above the effective limit
- **THEN** the response status is 413 and the request is not proxied to a backend

#### Scenario: Undeclared oversized body is rejected during the read
- **WHEN** a request exceeds the effective limit but declares no `Content-Length`
- **THEN** the request is still rejected with 413

### Requirement: Custom error pages
When a custom error page named `{statusCode}.html` is configured, the system SHALL write it as the response
body for a DockYarp-generated error response (status ≥ 400) that has not yet started and has no body;
responses already produced (for example streamed by a backend) SHALL be left unchanged, and when no page is
configured for the status the response is unchanged.

#### Scenario: Configured page is served
- **WHEN** a `404.html` page is configured and a request produces a bodiless 404
- **THEN** the response body is the configured page with content type `text/html`

#### Scenario: No page configured leaves the response unchanged
- **WHEN** no page is configured for the response's status code
- **THEN** the response body is left unchanged

### Requirement: Cluster endpoint de-duplication
When mapping a cluster to YARP, the system SHALL de-duplicate destinations by endpoint id (last definition
wins), so duplicate endpoints — for example from a repeated host in `VIRTUAL_HOST` or a repeated static
address — never fail configuration.

#### Scenario: Duplicate endpoints collapse to one destination
- **WHEN** a cluster contains two endpoints with the same id
- **THEN** the mapped YARP cluster has a single destination and mapping does not fail

### Requirement: Strip the inbound Proxy header
The system SHALL remove a client-supplied `Proxy` request header before forwarding a request to a backend, to
mitigate the httpoxy vulnerability.

#### Scenario: Client-supplied Proxy header is not forwarded
- **WHEN** a client sends a request carrying a `Proxy` header
- **THEN** the backend receives the request without a `Proxy` header

### Requirement: Response compression
The system SHALL compress responses (gzip and brotli) for compressible content types when the client indicates
support via `Accept-Encoding`. Compression SHALL be enabled by default and SHALL be disableable by
configuration. The system SHALL NOT compress a response that already carries a `Content-Encoding` (it does not
double-compress an upstream-encoded body).

#### Scenario: Compressible response is compressed
- **WHEN** compression is enabled and a client sends `Accept-Encoding: gzip` for a compressible text response
  with no upstream `Content-Encoding`
- **THEN** the response is returned with `Content-Encoding: gzip`

#### Scenario: Already-encoded response is not re-compressed
- **WHEN** a response already carries a `Content-Encoding`
- **THEN** the system forwards it without adding another compression layer

#### Scenario: Compression disabled by configuration
- **WHEN** compression is disabled by configuration
- **THEN** responses are returned without a `Content-Encoding` added by the proxy

### Requirement: gRPC backend protocol
The system SHALL support declaring a backend as gRPC via `VIRTUAL_PROTO=grpc` (plaintext/HTTP-2) or
`VIRTUAL_PROTO=grpcs` (TLS/HTTP-2). For such a backend the system SHALL contact the cluster over HTTP/2 exactly
(no version downgrade), so gRPC calls — including trailers — are proxied. `grpc` SHALL use the http scheme and
`grpcs` the https scheme for the backend address.

#### Scenario: gRPC backend uses HTTP/2
- **WHEN** a backend declares `VIRTUAL_PROTO=grpc`
- **THEN** the cluster contacts the backend over HTTP/2 (exact version) using the http scheme

#### Scenario: gRPCs backend uses TLS and HTTP/2
- **WHEN** a backend declares `VIRTUAL_PROTO=grpcs`
- **THEN** the cluster contacts the backend over HTTP/2 (exact version) using the https scheme

#### Scenario: gRPC is a recognized protocol
- **WHEN** `VIRTUAL_PROTO` is `grpc` or `grpcs`
- **THEN** it is accepted as a valid protocol (not reported as unsupported)

### Requirement: Per-host configuration overrides
The system SHALL support structured per-host and global configuration overrides layered onto the generated
routes. An override MAY inject response headers for a host; a `default` override SHALL apply to hosts without a
host-specific override. A host-specific override SHALL take precedence over the `default` one. Overrides SHALL
apply to routes regardless of their source (discovery or static config).

#### Scenario: Per-host response header is injected
- **WHEN** an override for `app.local` adds a response header
- **THEN** responses for `app.local` carry that header

#### Scenario: Default override applies to other hosts
- **WHEN** a `default` override adds a response header and a host has no specific override
- **THEN** responses for that host carry the default header

#### Scenario: Host-specific override wins over default
- **WHEN** both a `default` and an `app.local` override are configured
- **THEN** `app.local` uses its host-specific headers, not the default set

### Requirement: Static route replaces a discovered route
A static-config route with the same host and path as a discovered route SHALL replace the discovered route for
that host/path.

#### Scenario: Static route replaces a generated route
- **WHEN** a static-config route declares the same host and path as a discovered route
- **THEN** the static route definition is used instead of the discovered one

### Requirement: Per-cluster session affinity
The system SHALL support opt-in client-affinity ("sticky sessions") per cluster, configurable via the
`DOCKYARP_AFFINITY` label with one of three values: `ip-hash` (also `true`), `cookie`, or `custom-header`. When
affinity is not enabled, cluster behavior SHALL be unchanged (destinations selected purely by the configured
load-balancing policy). The system SHALL also support enabling affinity via `StaticConfig`'s per-cluster
`Affinity` field, with the same three values.

#### Scenario: Enabled via the native label
- **WHEN** a container sets `DOCKYARP_AFFINITY=ip-hash` (or `true`)
- **THEN** its cluster uses client-IP-hash affinity

#### Scenario: Disabled by default, no behavior change
- **WHEN** a cluster declares no `DOCKYARP_AFFINITY` and no `ip_hash`/`hash` `loadbalance` directive
- **THEN** its destinations are selected purely by the configured load-balancing policy, unchanged from today

#### Scenario: Reachable from static configuration
- **WHEN** a `StaticConfig` cluster entry sets its `Affinity` field to `cookie`
- **THEN** that cluster uses the cookie-based affinity policy, the same as the Docker label path

### Requirement: nginx-proxy loadbalance affinity translation
When `DOCKYARP_AFFINITY` is absent, the system SHALL fall back to translating the nginx-proxy compatibility
`loadbalance` directive (`com.github.nginx-proxy.nginx-proxy.loadbalance`): `ip_hash` or a `hash` directive (with
or without arguments) SHALL be treated as `ip-hash`; no other `loadbalance` value SHALL be translated to any
affinity policy, since open-source nginx has no equivalent of `cookie`/`custom-header`.

#### Scenario: Enabled via the nginx-proxy compat label
- **WHEN** a container sets `com.github.nginx-proxy.nginx-proxy.loadbalance` to `ip_hash;` or
  `hash $remote_addr consistent;`, and `DOCKYARP_AFFINITY` is not set
- **THEN** its cluster uses client-IP-hash affinity

#### Scenario: Native label takes precedence over the compat label
- **WHEN** a container sets both `DOCKYARP_AFFINITY=false` and a `loadbalance` directive of `ip_hash;`
- **THEN** affinity is disabled for that cluster (the native label wins, matching the existing
  `DOCKYARP_LB`/`loadbalance` precedence pattern)

### Requirement: Client-IP-hash affinity policy
The `ip-hash` policy SHALL deterministically select the same destination for requests carrying the same client
IP, hashing the first 3 octets of an IPv4 address (or the full IPv6 address), like nginx's own `ip_hash`. It
SHALL require no cookie, no response header, and no client-side state: it SHALL take effect from a client's very
first request, and SHALL NOT depend on Data Protection or any encrypted payload.

#### Scenario: Repeated requests from one client stick to one destination
- **WHEN** `ip-hash` affinity is enabled for a cluster with multiple healthy destinations and a client sends
  several requests from the same IP address
- **THEN** every request is routed to the same destination

#### Scenario: Clients in the same /24 subnet stay stable
- **WHEN** `ip-hash` affinity is enabled and two IPv4 clients share the same first 3 octets
- **THEN** both are routed to the same destination

#### Scenario: Different clients may land on different destinations
- **WHEN** `ip-hash` affinity is enabled and two clients have IP addresses hashing to different destinations
- **THEN** each client is consistently routed to its own selected destination, independent of the other's

#### Scenario: The failed destination's affinity is redistributed, not fatal
- **WHEN** `ip-hash` affinity is enabled and a request's previously-selected destination is no longer healthy
- **THEN** the request is redistributed to another healthy destination via the cluster's load-balancing
  policy, rather than the request failing

### Requirement: Cookie and custom-header affinity require Data Protection, degrading gracefully when absent
The `cookie` and `custom-header` policies encrypt the affinity key via ASP.NET Core Data Protection. When a
cluster requests one of them and `DataProtection:CertificatePath` is not configured, the system SHALL NOT apply
that policy; the cluster SHALL be served exactly as if no affinity were configured, and the system SHALL report
the situation at Error severity rather than the Warning used for other invalid per-container configuration.

#### Scenario: Cookie affinity applied when Data Protection is configured
- **WHEN** a cluster requests `cookie` affinity and `DataProtection:CertificatePath` is configured
- **THEN** the cluster uses YARP's `Cookie` session affinity policy

#### Scenario: Cookie affinity degrades gracefully without Data Protection
- **WHEN** a cluster requests `cookie` or `custom-header` affinity and `DataProtection:CertificatePath` is not
  configured
- **THEN** no affinity is applied to that cluster, its route continues to serve requests normally via ordinary
  load-balancing, and an Error-level diagnostic identifies the affected cluster and the missing requirement

#### Scenario: Other clusters are unaffected
- **WHEN** one cluster's `cookie`/`custom-header` affinity is degraded due to missing Data Protection
  configuration
- **THEN** every other cluster's routing and affinity configuration is unaffected

### Requirement: Connect-failure failover
When a request cannot be forwarded because the connection to the selected destination could not be established,
the system SHALL forward the same request to another selectable destination of the cluster, trying each
destination at most once. A failure that happens after the request started being sent to a backend SHALL NOT be
retried. When no destination accepts the connection, the client SHALL receive `502 Bad Gateway`.

#### Scenario: Request served despite a dead destination
- **WHEN** a cluster has one destination that refuses connections and one that accepts them, and a request is routed to the refusing one
- **THEN** the request is forwarded to the other destination and the client receives that destination's response, not `502`

#### Scenario: Request with a body is failed over intact
- **WHEN** a `POST` with a request body is routed to a destination that refuses the connection and another destination accepts connections
- **THEN** the other destination receives the complete, unmodified body

#### Scenario: No destination accepts the connection
- **WHEN** every destination of a cluster refuses connections
- **THEN** the client receives `502 Bad Gateway` after each destination was tried once

#### Scenario: Failure after sending is not retried
- **WHEN** a destination accepts the connection and the request, then fails before or while responding
- **THEN** the request is not forwarded to another destination and the error is returned to the client

#### Scenario: Single-destination cluster
- **WHEN** a cluster's only destination refuses the connection
- **THEN** the client receives `502 Bad Gateway` without any retry

### Requirement: Global request body-size limit
The system SHALL apply the limit `Proxy:MaxRequestBodySize` (in bytes, default 30,000,000) to a request whose route
defines no limit of its own. A route's own limit SHALL win, whether higher or lower. In both places `0` SHALL mean
unlimited. A negative global limit SHALL stop the application at startup.

#### Scenario: The global limit applies to a route without one
- **WHEN** `Proxy__MaxRequestBodySize=50000000` is set and a request matches a route with no limit of its own
- **THEN** the request's maximum body size is 50,000,000 bytes

#### Scenario: The default global limit
- **WHEN** neither the route nor the configuration defines a limit
- **THEN** the request's maximum body size is 30,000,000 bytes

#### Scenario: The route's limit wins over the global one
- **WHEN** the global limit is 1,000 bytes and a route defines 5,000, or the other way round
- **THEN** the route's own value applies

#### Scenario: Unlimited uploads
- **WHEN** the effective limit is `0` and a client uploads more than 30,000,000 bytes
- **THEN** the whole body reaches the backend

#### Scenario: A negative global limit
- **WHEN** `Proxy__MaxRequestBodySize=-1` is set
- **THEN** the application fails to start with an error naming the key

### Requirement: Body-size refusal warning
When the system rejects a request because its body exceeds the effective limit, it SHALL log one warning naming the
route's host, the limit, and the setting the limit comes from, plus the declared size when there is one.

#### Scenario: Declared oversized body
- **WHEN** a request declares a `Content-Length` above the effective limit
- **THEN** one warning names the host, the limit, its source, and the declared size, without a stack trace

#### Scenario: Undeclared oversized body
- **WHEN** a body sent without a `Content-Length` exceeds the effective limit
- **THEN** one warning names the host, the limit, and its source

#### Scenario: A backend's own 413
- **WHEN** a request within the limit is proxied and the backend itself answers 413
- **THEN** the response is passed through and no body-size warning is logged

### Requirement: Response of a cluster without endpoints
A request whose route targets a cluster with no endpoint SHALL be answered `503` with a `Retry-After` header of 10
seconds, without contacting a backend. Host matching, HTTPS redirection and access control SHALL apply first, and a
custom error page for `503` SHALL be used when one exists. Such a route SHALL keep its precedence over the default
host, wildcard hosts and shorter paths.

#### Scenario: Known host without a container
- **WHEN** a request targets a host whose cluster has no endpoint
- **THEN** the response is `503` with `Retry-After: 10`

#### Scenario: Unknown host
- **WHEN** a request targets a host that no route matches
- **THEN** the default response is returned, without `Retry-After`

#### Scenario: Default host is configured
- **WHEN** `Routing:DefaultHost` names another host and a request targets a host whose cluster has no endpoint
- **THEN** the response is `503`, not the default host's content

#### Scenario: Protected host
- **WHEN** the host requires Basic Auth and the request carries no credentials
- **THEN** the response is `401`

#### Scenario: Custom error page
- **WHEN** a `503.html` error page is configured
- **THEN** the response carries that page and the `Retry-After` header
