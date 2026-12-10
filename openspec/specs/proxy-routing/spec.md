# proxy-routing Specification

## Purpose
Defines DockYarp's internal routing model (routes, clusters, endpoints and per-host metadata), the thread-safe
versioned store that holds it, the configuration sources feeding it and their precedence, and how a request's host
and path select a route.
## Requirements
### Requirement: Internal route model
The system SHALL represent a route with a host pattern, an optional path prefix, a priority, a target
cluster identifier, and optional request transforms, using types owned by `DockYarp.Core` that are
independent from YARP configuration types.

#### Scenario: Route targets a cluster
- **WHEN** a route with host `app.local` and target cluster `app` is present in the active configuration
- **THEN** the model exposes that route as mapping host `app.local` to cluster id `app`

#### Scenario: Route model carries no YARP types
- **WHEN** the route model is compiled
- **THEN** it depends only on the BCL and no reference to YARP assemblies is required by `DockYarp.Core`

### Requirement: Cluster and endpoint model
The system SHALL represent a cluster identified by a stable id, containing one or more endpoints (each a
destination address), a load-balancing policy, and an optional health-check configuration.

#### Scenario: Cluster with multiple endpoints
- **WHEN** a cluster `app` is defined with endpoints `http://10.0.0.1:8080` and `http://10.0.0.2:8080`
- **THEN** the model exposes cluster `app` with exactly those two endpoints

#### Scenario: Endpoint added to an existing cluster
- **WHEN** a second endpoint is added to cluster `app`
- **THEN** the resulting cluster snapshot contains both the original and the new endpoint

### Requirement: Per-host TLS metadata
The system SHALL allow a route/host to carry TLS metadata (certificate host name, contact email, an HTTPS
method controlling HTTP↔HTTPS behavior, and an optional per-host HSTS policy) so that downstream TLS and
security capabilities can consume it without re-parsing labels.

#### Scenario: Host flagged for a certificate
- **WHEN** a route for host `app.local` declares certificate host `app.local` and email `admin@example.com`
- **THEN** the model exposes that host as requiring a certificate for `app.local` with that contact email

#### Scenario: Host carries an HTTPS method
- **WHEN** a route's TLS metadata sets the HTTPS method to `noredirect`
- **THEN** the model exposes that method for the security layer to apply

#### Scenario: Host carries an HSTS policy
- **WHEN** a route's TLS metadata sets a per-host HSTS policy
- **THEN** the model exposes that policy for the security layer to apply

### Requirement: Thread-safe versioned configuration store
The system SHALL provide a configuration store that publishes an immutable snapshot of all routes and
clusters, updates the snapshot atomically, and exposes a monotonically increasing version. Readers MUST
never observe a partially applied update.

#### Scenario: Atomic snapshot swap
- **WHEN** the store is updated with a new set of routes while a reader holds a previously obtained snapshot
- **THEN** the reader's snapshot remains unchanged and a subsequently obtained snapshot reflects the update

#### Scenario: Version increments on update
- **WHEN** the store applies an update that changes routes or clusters
- **THEN** the snapshot version is strictly greater than the version before the update

#### Scenario: No-op update does not churn readers
- **WHEN** the store is asked to apply a set identical to the current snapshot
- **THEN** the published snapshot reference and its version are left unchanged

### Requirement: Host and path matching
The system SHALL select, for a given request host and path, the matching route by **host specificity first**
(as in nginx-proxy), then, among routes for the same host, by highest priority and then the longest matching path
prefix. An exact host match SHALL support a bare IPv4 address as the host. Host precedence SHALL be exact host,
then leading wildcard, then trailing wildcard, then regex.

#### Scenario: Exact host preferred over wildcard
- **WHEN** routes exist for host `app.local` and for wildcard `*.local`, and a request targets `app.local`
- **THEN** the route for `app.local` is selected

#### Scenario: Exact host wins over a higher-priority wildcard
- **WHEN** an exact-host route and a wildcard route both match a request and the wildcard route has the higher
  priority
- **THEN** the exact-host route is still selected, because host specificity precedes priority (priority only
  orders routes for the same host)

#### Scenario: Leading wildcard preferred over trailing wildcard
- **WHEN** both a leading-wildcard route and a trailing-wildcard route match a request
- **THEN** the leading-wildcard route is selected

#### Scenario: Wildcard preferred over regex
- **WHEN** both a wildcard route and a regex route match a request
- **THEN** the wildcard route is selected

#### Scenario: Longest path prefix wins
- **WHEN** two routes match host `app.local` with path prefixes `/` and `/api`, and a request targets `/api/orders`
- **THEN** the route with path prefix `/api` is selected

#### Scenario: No matching route
- **WHEN** no route matches the request host
- **THEN** matching yields no route and the caller can return a not-found/no-route response

#### Scenario: Raw IPv4 host is matched exactly
- **WHEN** a route's host is a bare IPv4 address and a request targets that address as its `Host`
- **THEN** the route is selected

### Requirement: Wildcard host patterns
A leading wildcard `*.suffix` SHALL match a subdomain of **any depth**, and a **trailing** wildcard `prefix.*`
SHALL match any host beginning with `prefix.`.

#### Scenario: Wildcard matches a nested subdomain
- **WHEN** a route for wildcard `*.local` exists and a request targets a nested subdomain `a.b.local` with no
  exact route
- **THEN** the wildcard route is selected

#### Scenario: Trailing wildcard matches any suffix
- **WHEN** a route for trailing wildcard `app.*` exists and a request targets `app.example.com` with no exact or
  leading-wildcard route
- **THEN** the trailing-wildcard route is selected

### Requirement: Regex host matching
A host beginning with `~` SHALL be treated as a **regex** matched against the request host, compiled with a
bounded match timeout, and SHALL fail closed on a timeout or an invalid expression.

#### Scenario: Regex host matches
- **WHEN** a route for `~^app-\d+\.example\.com$` exists and a request targets `app-42.example.com` with no more
  specific route
- **THEN** the regex route is selected; a host that does not match the expression is not routed to it

#### Scenario: Invalid or slow host regex fails closed
- **WHEN** a route's host regex is invalid, or matching it exceeds the match timeout
- **THEN** the route is not selected for that request

### Requirement: Configuration sources and precedence
The system SHALL build the active configuration by merging routes and clusters from a static
configuration source and from dynamic sources (e.g. Docker discovery), applying a deterministic
precedence, and logging conflicts (e.g. two sources claiming the same host) without discarding the whole
configuration.

#### Scenario: Dynamic source adds a route
- **WHEN** the static configuration is empty and a dynamic source contributes a route for `app.local`
- **THEN** the active configuration contains the route for `app.local`

#### Scenario: Conflicting host is resolved and logged
- **WHEN** the static source and a dynamic source both define a route for host `app.local`
- **THEN** the configured precedence decides the winner and the conflict is logged with both sources identified

#### Scenario: One invalid source entry does not drop the rest
- **WHEN** a dynamic source contributes one invalid route and several valid ones
- **THEN** the invalid entry is skipped and logged while the valid routes are still applied

### Requirement: Configuration change notification
The route configuration store SHALL notify observers when it publishes a new snapshot, and SHALL NOT
notify them when an update is a no-op (identical content). The notification enables consumers such as the
YARP integration to reload without polling.

#### Scenario: Observers notified on content change
- **WHEN** an update changes the published routes or clusters
- **THEN** registered observers are notified after the new snapshot becomes current

#### Scenario: No notification on a no-op update
- **WHEN** an update is applied whose content is identical to the current snapshot
- **THEN** no change notification is raised

### Requirement: Route authentication metadata
The routing model SHALL allow a route to carry optional Basic Auth credentials (username, password, and an
optional realm) so the security capability can protect it. The routing model only stores this metadata; it
performs no authentication itself.

#### Scenario: Route carries Basic Auth credentials
- **WHEN** a route is configured with a username and password
- **THEN** the route exposes those credentials (and optional realm) for the security layer to enforce

#### Scenario: Route without credentials is unprotected
- **WHEN** a route is configured without auth credentials
- **THEN** the route exposes no credentials and is not protected

### Requirement: Backend scheme on endpoints
The routing model SHALL allow a cluster endpoint to carry a backend scheme (at least `http` and `https`),
defaulting to `http`, so downstream proxying can target HTTPS backends.

#### Scenario: Endpoint exposes its scheme
- **WHEN** an endpoint is created with scheme `https`
- **THEN** the endpoint's address targets the backend over HTTPS

#### Scenario: Default scheme is http
- **WHEN** an endpoint is created without an explicit scheme
- **THEN** the endpoint targets the backend over HTTP

### Requirement: Default host selection
The system SHALL support designating a default host whose route also matches requests whose host matches no
other route, so a chosen backend serves unknown hosts. When no default host is configured, an unmatched
host yields no route.

#### Scenario: Default host serves unknown hosts
- **WHEN** a default host `app.local` is configured and a request arrives for `unknown.example`
- **THEN** the request is matched to the default host's route

#### Scenario: No default host means no match
- **WHEN** no default host is configured and a request arrives for an unknown host
- **THEN** matching yields no route

### Requirement: Route client-certificate requirement
The routing model SHALL allow a route to carry a client-certificate requirement (`none` (default),
`optional`, or `required`) so the security capability can enforce mutual TLS per host.

#### Scenario: Route requires a client certificate
- **WHEN** a route is created with a client-certificate requirement of `required`
- **THEN** the model exposes that requirement for the security layer to enforce

#### Scenario: Default requirement is none
- **WHEN** a route is created without a client-certificate requirement
- **THEN** the model exposes a requirement of `none`

### Requirement: Proxy tuning in the routing model
The routing model SHALL allow a cluster to carry an optional request timeout and a route to carry an
optional maximum request body size, so the proxy layer can apply per-backend timeouts and per-route upload
limits.

#### Scenario: Cluster carries a request timeout
- **WHEN** a cluster is created with a request timeout
- **THEN** the model exposes that timeout for the proxy layer

#### Scenario: Route carries a body-size limit
- **WHEN** a route is created with a maximum request body size
- **THEN** the model exposes that limit for the proxy layer

### Requirement: Static configuration source
The system SHALL load routes and clusters from a static configuration file when one is configured, as a
`Static` configuration contribution, and SHALL merge it with dynamic (discovery) contributions using the
existing precedence (static wins on conflicts). When no file is configured, the static contribution SHALL be
empty. Static configuration SHALL be applied whether or not Docker discovery is enabled.

#### Scenario: Static routes and clusters are loaded
- **WHEN** a static configuration file declares a cluster `api` with an address and a route `api.local` → `api`
- **THEN** the routing store serves a route for `api.local` targeting that cluster

#### Scenario: Static configuration wins over discovery
- **WHEN** both the static file and Docker discovery define a route for the same host and path
- **THEN** the static definition is the one applied

#### Scenario: No file yields an empty contribution
- **WHEN** no static configuration file is configured
- **THEN** the static contribution is empty and only discovered routes (if any) are served

### Requirement: Regex path matching
The system SHALL support a `VIRTUAL_PATH` expressed as a `~`-prefixed regular expression, routing a request to
that route when the request path matches the expression. The regex SHALL be compiled with a bounded match
timeout and SHALL fail closed on a timeout or an invalid expression. A prefix path SHALL take precedence over a
regex path. `VIRTUAL_DEST` SHALL NOT apply to a regex path, and any destination SHALL be ignored in that case.

#### Scenario: Invalid or slow path regex fails closed
- **WHEN** a route's `VIRTUAL_PATH` regex is invalid, or matching it exceeds the match timeout
- **THEN** the request is not routed to that route and is not stalled

#### Scenario: Regex path matches
- **WHEN** a route sets `VIRTUAL_PATH=~^/(app1|alt1)/` and a request targets `/app1/x`
- **THEN** the request is routed to that route; a request to `/other` is not

#### Scenario: Prefix path preferred over regex path
- **WHEN** a prefix-path route and a regex-path route both match a request
- **THEN** the prefix-path route is selected

#### Scenario: VIRTUAL_DEST ignored for a regex path
- **WHEN** a regex `VIRTUAL_PATH` is combined with a `VIRTUAL_DEST`
- **THEN** no path rewrite is applied (the destination is ignored)

### Requirement: Default response for unmatched requests
When a request matches no route and no default host, the system SHALL return a configurable default response:
either a fixed status code (the default) or a redirect to a configured target. A redirect target MAY use the
templates `$scheme`, `$host`, and `$request_uri`, with `$$` denoting a literal `$`. A configured default host
SHALL take precedence over this default response.

#### Scenario: Default status for unmatched request
- **WHEN** no default redirect is configured and a request matches no route or default host
- **THEN** the response is the configured default status code

#### Scenario: Default redirect with substitution
- **WHEN** the default response is configured to redirect to `https://$host$request_uri` and an unmatched request
  arrives for host `app.local` and path `/x?a=1`
- **THEN** the response is a redirect whose `Location` is `https://app.local/x?a=1`

#### Scenario: Default host precedence
- **WHEN** a default host is configured and a request matches no explicit route
- **THEN** the default host serves the request rather than the default response

