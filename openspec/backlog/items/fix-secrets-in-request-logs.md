---
id: fix-secrets-in-request-logs
capability: admin-api
agent: AG-SEC
tier: B-runtime
priority: high
status: proposed
nginx-proxy: nginx logs the full request line (DockYarp aims to do better here)
provenance: 2026-12-10 log review, confirmed by 2026-12-29 field feedback
---

## Why
Many applications accept an API key in the query string (`?apikey=…`). DockYarp can write it to its logs, which
are often shipped to other tools and kept for a long time.

## DockYarp today
- **On by default**: YARP's forwarder logs `Proxying to <url>` at Information with the query string, and
  `appsettings.json` has no `Yarp` log level, so `Default: Information` applies.
- **Opt-in**: the access log's `Query` and `Referer` fields (`AccessLogFields.Build`) are written as received. The
  default access-log line does not contain the query.

## Proposed change (sketch)
- Stop the default leak: raise the YARP forwarder category to Warning in the shipped configuration.
- Mask the values of sensitive parameters in `Query` and `Referer` (built-in list such as `apikey`, `api_key`,
  `token`, `access_token`, `password`, extensible by configuration), keeping the parameter names.
- Beware: the configuration binder appends to a non-empty array default (see `AccessLogOptions`).
- Check other sinks: exception messages, OpenTelemetry attributes, dashboard.

## Acceptance criteria (→ scenarios)
- **WHEN** a request with `?apikey=secret` is proxied with the default configuration **THEN** `secret` appears in
  no log line.
- **WHEN** `Query` or `Referer` is selected **THEN** sensitive values are masked and other parameters are intact.
- **WHEN** the operator adds a parameter name **THEN** it is masked in addition to the built-in ones.
