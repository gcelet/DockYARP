---
id: add-global-max-body-size
capability: yarp-dynamic-config
agent: AG-RP
tier: B-runtime
priority: high
status: proposed
nginx-proxy: "`client_max_body_size` in a proxy-wide conf.d file"
provenance: 2026-12-29, field feedback from an nginx-proxy migration
---

## Why
A host without `DOCKYARP_MAX_BODY_SIZE` is subject to Kestrel's built-in 30,000,000-byte limit, which nothing in
the configuration reveals or changes. Larger uploads fail, and the log shows a long exception rather than the cause.
nginx-proxy operators usually set this once for the whole proxy.

## DockYarp today
- `RequestBodySizeMiddleware` (`src/DockYarp.App/ReverseProxy/`) only acts when the route sets a limit; no code
  configures Kestrel's `Limits.MaxRequestBodySize`.
- A per-route limit answers a declared oversized body with a clean `413`, but logs nothing. A body over Kestrel's
  own limit fails while being read.

## Proposed change (sketch)
- Global default limit in the application configuration (with a value for "unlimited"); the per-container key wins.
- Apply the up-front `413` to the effective limit, whatever its origin, and log one short line with host, limit and
  declared size, without a stack trace. Cover chunked bodies too.
- Document the default on the site and in the migration page.

## Acceptance criteria (→ scenarios)
- **WHEN** a global limit is set and a host declares none **THEN** the global limit applies.
- **WHEN** a host declares its own limit **THEN** it wins, whether higher or lower.
- **WHEN** a body exceeds the effective limit **THEN** the client gets `413` and one log line names the limit.
