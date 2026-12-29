# Admin API & observability (DockYarp.AdminApi)

DockYarp exposes a protected, read-only admin API and Prometheus metrics on the proxy host. Explicit
endpoints take routing precedence over YARP's catch-all, so `/api/*` and `/metrics` are served by the host
and everything else is proxied — but only when the admin surface is turned on (see Protection below); by
default it's off, and neither path is intercepted at all.

## Endpoints

| Endpoint | Returns |
|---|---|
| `GET /api/routes` | Active routes (sanitized — see below). |
| `GET /api/clusters` | Active clusters with their endpoints. |
| `GET /api/certs` | Stored certificates (host + expiry, no private keys) from the certificate store. |
| `GET /api/health` | Overall status (`Healthy`/`Degraded`) with route/cluster/certificate counts and Docker discovery status (`connected`/`disconnected`/`disabled`). |
| `GET /metrics` | OpenTelemetry metrics in Prometheus format (unauthenticated, for scrapers). |

Responses are **sanitized DTOs**: a route exposes `requiresAuth` (bool) but never the Basic Auth password.

## Protection

The whole admin surface — `/api/*`, `/metrics`, and the dashboard — is off by default
(`AdminApi:Surface: Disabled`): neither path is mapped, so a backend that happens to expose its own
`/api/*` or `/metrics` route is never shadowed. Set `AdminApi:Surface` to `Api` (JSON endpoints +
`/metrics`, no dashboard) or `ApiAndDashboard` to turn it on. Either value **requires `AdminApi:Host`** —
the app fails to start otherwise — so once enabled, the surface only ever answers on that dedicated host.

Once enabled, `/api/*` is additionally guarded by an `X-Api-Key` header compared (fixed-time) against
`AdminApi:ApiKey`. A missing or invalid key yields 401. `/metrics` is left unauthenticated so Prometheus
can scrape it (still host-scoped, just not key-protected).

```jsonc
// appsettings.json
{ "AdminApi": { "Surface": "Api", "Host": "admin.internal.example", "ApiKey": "<your-key>" } }
```

## Metrics

`DockYarpMetrics` owns a `Meter("DockYarp")` with observable gauges read from the routing store:

| Instrument | Meaning |
|---|---|
| `dockyarp.routes` | Active route count. |
| `dockyarp.clusters` | Active cluster count. |
| `dockyarp.endpoints` | Total endpoints across clusters. |

The host wires `AddOpenTelemetry().WithMetrics(m => m.AddMeter("DockYarp").AddPrometheusExporter())` and
`MapPrometheusScrapingEndpoint()`. The meter is created eagerly at startup so the gauges are present for the
first scrape.

## Access logging

`AccessLogMiddleware` runs first in the pipeline and emits a **structured** access-log entry per request
(client address, method, scheme, host, path, response status, elapsed ms) via source-generated logging — covering
proxied requests, redirects, and unmatched responses. With `AccessLog:Fields`, the selected fields are logged as an
`AccessLogEntry` state whose `ToString()` is the rendered `key=value` line, so the JSON formatter shows that line as
`Message`. Every request-derived value goes through `AccessLogFields.Escape` (control characters → `\xNN`):
Kestrel decodes `%0A`, `%0D` and `%1B` in the path, and an unescaped value could forge log lines.
Before that, `SensitiveQueryMasker` replaces the values of credential-like parameters in `Query` and `Referer` with
`***`: a built-in name list plus `AccessLog:MaskedQueryParameters`. YARP's own `Proxying to <url>` line would write the
query unmasked, so the shipped `appsettings.json` keeps `Yarp.ReverseProxy.Forwarder.HttpForwarder` at `Warning`.
Disable the access log with `AccessLog:Enabled=false`, and exclude paths on
every host with `AccessLog:ExcludedPathPrefixes` (none by default; the configured items are the whole list).
Exclusion of DockYarp's own endpoints follows the endpoint, not the path: the Prometheus scrape endpoint carries
`AccessLogExclusion` metadata and is never logged, while the same path proxied to a backend on another host is.
The rendered format
follows the configured logging provider: enable JSON with the console logger, e.g.

```jsonc
// appsettings.json
{ "Logging": { "Console": { "FormatterName": "json" } } }
```

## Note

Admin endpoints are path-based and, when enabled, scoped to `AdminApi:Host`; a dedicated admin **port**
(as opposed to host) is a possible future option.
