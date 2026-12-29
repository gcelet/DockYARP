# Design

## Context

`ContainerMapper.Map` skips `Unhealthy` and `Starting` containers before reading their labels, so a host whose
containers are all excluded produces neither route nor cluster.

Measured on 2026-12-29 with the real application and a static configuration:

| Request | Answer |
|---|---|
| host whose cluster has no address | `503`, custom `503.html` served, no `Retry-After`, two YARP warnings per request |
| host that does not exist | `404` |

So YARP already does most of the work once the route exists. nginx-proxy's `nginx.tmpl` (main branch, same day)
contains no health condition: every running container is an upstream.

## Goals / Non-Goals

**Goals:**
- Tell "not ready yet" from "does not exist", for clients and for the operator.
- Offer nginx-proxy's behavior for `starting` containers to those who want it.

**Non-Goals:**
- Stopped or removed containers: discovery lists running containers only, so their host is unknown, as today.
- A healthy container without a reachable address: still skipped with its warning.
- A `Retry-After` on other errors, such as a `502` from a backend that refuses connections.
- Per-container opt-in, or a configurable `Retry-After`: no need reported.

## Decisions

### D1 — An excluded container declares its hosts without an endpoint
The mapper reads the labels of excluded containers too, for `VIRTUAL_HOST` and `VIRTUAL_HOST_MULTIPORTS`, and creates
the route and cluster with no endpoint for them. Everything that reads the routes then works unchanged: host
matching, HTTPS redirect, Basic Auth, client certificates, TLS policy, ACME.

Alternative rejected: a separate list of "known hosts" consulted by the default response. Each consumer above would
need to learn about it.

### D2 — Healthy containers are mapped first
A route takes its settings from the first container of its group. Containers are therefore processed in a stable
order: routable, then `starting`, then `unhealthy`. An excluded container never decides the settings of a host that a
healthy one serves, so those hosts keep exactly today's configuration. When a host is declared through both
`VIRTUAL_HOST` and `VIRTUAL_HOST_MULTIPORTS`, a declaration without endpoint is dropped if the other one has some.

### D3 — `503` and `Retry-After: 10`, written by DockYarp
A middleware at the head of the proxy pipeline answers when the cluster has no destination at all, and stops there,
which also avoids YARP's two warnings per request. It runs after the security middlewares: a protected host still
answers `401`/`403`, and a redirect to HTTPS still comes first.

Ten seconds: discovery reacts to `health_status` events within seconds, so the wait is Docker's own probe interval
(30 s by default, often 5 to 10). A longer value would delay clients after the container is ready.

A cluster whose destinations exist but are temporarily out of rotation after a connection failure is not concerned.
A static cluster declared without addresses is, and gets the same answer.

### D4 — The known host wins
Its route is matched like any other, so it wins over a default host, a wildcard, or a shorter path. Serving another
application's page under the host name of one that is starting would be more misleading than the `404`. The static
configuration keeps its precedence over discovered routes.

When the excluded container backs `Routing:DefaultHost`, unmatched hosts get the `503` as well: their configured
backend is the one that is not ready.

### D5 — `Docker:RouteStartingContainers`, off by default
It is decided per cluster: its endpoints are the routable containers or, when there are none and the key is on, the
`starting` ones. The default stays off because an application that is starting often answers with errors, or refuses
the connection (`502`), which is what its health check is meant to hide.

### D6 — ACME does not wait for health
A host in the routes is a host to certify. Since DockYarp answers the HTTP-01 challenge itself, the backend's state
does not matter. An application that never becomes healthy gets a certificate too, as with acme-companion; the
existing back-off limits retries after failures.

### D7 — Messages
The exclusion warning keeps its text. A container whose labels are unusable only reports that problem, since it has
no host to keep. With the opt-in on, a `starting` container is never reported as excluded, and one without a reachable
address is skipped with a warning like a healthy one.
The dashboard cell reads "no available container" instead of being empty; the JSON API shows an empty `endpoints`
list, with no new field.

## Risks / Trade-offs

- [A monitor that expects the default host or a wildcard to answer sees a `503`] → described in the docs.
- [More certificates requested, for containers that stay unhealthy] → one order per host, as with nginx-proxy.
- [A client that ignores `Retry-After` keeps polling] → the answer is produced without contacting a backend.
