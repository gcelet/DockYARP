# Design

## Context

Measured on 2026-12-29 with the real application (Kestrel, HTTP/1.1, a static route without a limit, a backend that
counts the bytes it receives):

| Request | Client | Backend | DockYarp's log |
|---|---|---|---|
| 29,000,000 bytes | 200 | receives everything | access log only |
| 31,000,000 bytes, declared | 413 | connection opened, 0 byte | `HttpForwarder[48]` with a long stack trace |
| 31,000,000 bytes, chunked | 413 | about 29.9 MB, then aborted | same |
| 31,000,000 bytes, no matching route | 404 | not contacted | access log only |

`RequestBodySizeMiddleware` refuses a declared oversized body and sets `IHttpMaxRequestBodySizeFeature`, but only for
a route with a limit. `RouteLookup` already resolves the default host.

## Goals / Non-Goals

**Goals:**
- One visible, configurable limit for the whole proxy, overridable per container in both directions.
- A cheap refusal and a readable reason in the log when the size is declared.

**Non-Goals:**
- Unit suffixes (`50m`): the existing label is in bytes, and both keys stay consistent.
- Removing YARP's stack trace for a **chunked** body (see D4).
- Changing the limit of requests that reach no route (admin API, unmatched hosts): they keep Kestrel's.
- A per-route limit in the static configuration file: it has no such field today, so the global limit applies.
- Showing the effective limit in the admin API, which keeps reporting the declared per-route value.

## Decisions

### D1 — `Proxy:MaxRequestBodySize`, default 30,000,000
The `Proxy` section already holds proxy-wide behavior. The default equals Kestrel's, written in DockYarp's code so
that it is documented and does not move with the framework. nginx's 1 MB default was rejected: it would break
uploads that work today. A negative value stops the application at startup with a message naming the key, as an
invalid `AdminApi` configuration does.

### D2 — `0` means unlimited, in both places
It is nginx's convention. In the model, `RouteRule.MaxRequestBodySize` is `null` for "not declared" and `0` for
"unlimited"; the middleware turns `0` into the feature's `null`. A negative or non-numeric label is still ignored
with a warning, whose text now says that the global limit applies.

### D3 — Applied per request in the existing middleware
The effective limit is `route.MaxRequestBodySize ?? options.MaxRequestBodySize`, set for every request that matches a
route. Alternative rejected: setting Kestrel's global `Limits.MaxRequestBodySize`. It would also lift the limit of
the admin endpoints when the operator chooses "unlimited", and the middleware is needed for the early refusal anyway.

An upgraded connection (WebSocket) reports a read-only feature and is left alone, as today.

### D4 — One warning line
A source-generated `LoggerMessage` at Warning: `Request body too large for {Host}: {DeclaredSize} bytes declared,
limit {Limit} bytes ({LimitSource}).`, where the source is `Proxy:MaxRequestBodySize` or `DOCKYARP_MAX_BODY_SIZE`.
The host comes from the matched route, not from the request header, so the line cannot be forged.

For a chunked body the size is unknown until the limit is crossed. The middleware then logs the same line without a
size once the pipeline returns, when the status is 413 and YARP's `IForwarderErrorFeature` reports a
request-body error of the client. A `413` sent by the backend itself has no such error and logs nothing. YARP's own
line and stack trace remain in this case: hiding them would mean dropping its category, which also carries real
forwarding errors.

## Risks / Trade-offs

- [`0` changes meaning for a container that declares it] → It was reported as invalid until now, and its author most
  likely meant "unlimited". Called out in the commit body.
- [Unlimited uploads can fill a backend] → Opt-in only; the docs recommend a high value rather than `0`.
- [Long-lived streaming requests] → The limit counts the whole request body, so a long client stream is cut at 30 MB
  as today; the docs point to the setting.
