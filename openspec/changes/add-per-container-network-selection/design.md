# Design

## Context

Reproduced on 2026-12-29 with the Docker image: a proxy and a backend both on networks `a` and `b`, the backend
listening on its `b` address only. Every request gets `502`. The log shows the proxy's two networks, then YARP's
connection errors with the container id. It never names the network used, nor the other one.

`NetworkAddressSelector.Select` returns only an address. The container's configuration is parsed later, in
`ContainerMapper`, when the networks are no longer known. nginx-proxy's `nginx.tmpl` (main branch, same day) keeps the
first reachable network in name order and has no per-container choice.

## Goals / Non-Goals

**Goals:**
- Let a container say which network to use.
- Make a guess visible, with what is needed to correct it.

**Non-Goals:**
- Trying the other networks after a failed connection: it would hide the configuration problem and delay requests.
- Several endpoints for one container: it would skew load balancing (nginx-proxy avoids it for the same reason).
- Reacting to `docker network connect`: item `add-network-event-reconcile`.
- A choice per port with `VIRTUAL_HOST_MULTIPORTS`: a container has one address for all its ports.

## Decisions

### D1 — `DOCKYARP_NETWORK`, holding the Docker network name
It follows the other DockYarp-only settings and is read like them: label or environment variable, the variable winning.
The value is the name Docker shows, which Compose prefixes with the project (`shop_backend`), and is compared exactly.
The warnings print real names, so the right value can be copied from them.

### D2 — Order of choice
1. `DOCKYARP_NETWORK`, when the container has an address on it and the proxy is attached to it (or the proxy's networks
   are unknown).
2. `Docker:PreferredNetwork`, as today.
3. The first usable network by name, as today.

An unusable `DOCKYARP_NETWORK` falls through instead of excluding the container: a typo should not take down an
application that works without the setting. Unlike `PreferredNetwork`, it is checked against the proxy's networks,
since an unreachable address could only produce `502`s.

A container in host network mode has no choice to make: the setting is reported as unusable and ignored.

### D3 — The selection says how it was made
The selector returns the address, the network picked, the usable networks, and the reason (container setting, global
setting, only candidate, guess). `DockerContainerSource` turns the two cases worth reporting into one message on
`ContainerInfo`. The selector stays pure, so every case is unit-tested without Docker.

### D4 — One warning per container
The reconciler logs the message, with its own text and event id, for containers that declare `VIRTUAL_HOST` or
`VIRTUAL_HOST_MULTIPORTS`: a database on two networks is none of the proxy's business. It remembers the last message
per container id and logs again only when the message changes; containers that are gone are forgotten.

Messages:
- `{Container}: reachable on several networks (a, b); using 'a', the first by name. Set DOCKYARP_NETWORK on the
  container, or Docker:PreferredNetwork, to choose.`
- `{Container}: DOCKYARP_NETWORK 'x' is not usable (usable: a, b); using 'a' instead.`

When the proxy's own networks are unknown, the first message counts every network of the container: the guess is then
even less certain.

## Risks / Trade-offs

- [New warnings on setups that work] → once per container and per start; setting either key silences them.
- [The proxy's networks are read at startup] → a network attached later counts as unusable until a restart, as today.
