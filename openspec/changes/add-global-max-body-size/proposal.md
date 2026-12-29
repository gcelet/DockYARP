# Proposal

## Why

A host without `DOCKYARP_MAX_BODY_SIZE` is subject to Kestrel's built-in limit of 30,000,000 bytes. Nothing in
DockYarp's configuration or documentation shows this limit, and nothing can change it for the whole proxy: an
operator who migrates from nginx-proxy, where `client_max_body_size` is usually set once, must label every container.

When an upload hits that limit, the client gets a `413`, but DockYarp first opens a connection to the backend, then
logs an exception of several dozen lines. An upload rejected by a per-container limit logs no reason at all.

## What Changes

- **New key `Proxy:MaxRequestBodySize`** (bytes, default `30000000`, `0` = unlimited): the limit for every proxied
  host that declares none. The default is today's effective limit, so nothing changes until an operator sets it.
- **`DOCKYARP_MAX_BODY_SIZE` wins over it**, whether higher or lower, and now accepts `0` for unlimited, like
  nginx's `client_max_body_size 0`. Until now `0` was reported as invalid and ignored.
- **The up-front `413` covers the global limit too**: a request that declares a larger body is refused without
  contacting the backend.
- **One short warning per refused body**, naming the host, the limit, where it comes from, and the declared size.
- Docs: the new key, `0`, and a row in the nginx-proxy migration page (nginx's own default is 1 MB).

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `yarp-dynamic-config`: new requirements for the global limit and the refusal warning; `Per-route request
  body-size limit` now applies the effective limit to every routed request.
- `docker-discovery`: `Proxy tuning labels` accepts `0` for `DOCKYARP_MAX_BODY_SIZE`.

## Impact

- **Code**: `DockYarp.App` (`RequestBodySizeMiddleware`, a new options type, registration), `DockYarp.Docker`
  (`LabelParser`, the warning text in `ContainerMapper`), XML docs of `RouteRule.MaxRequestBodySize`.
- **Tests**: `DockYarp.IntegrationTests` (including a real Kestrel listener) and `DockYarp.Docker.Tests`.
- **Behavior**: a container that already declares `DOCKYARP_MAX_BODY_SIZE=0` becomes unlimited instead of falling
  back to 30 MB. Refused uploads add a warning line.
