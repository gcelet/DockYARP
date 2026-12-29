# Design

## Context

See `proposal.md` for the two leaks. Measured on 2026-12-29 with the real application, a static route, and requests
carrying `?apikey=…` and a `Referer` with `?token=…`:

| Log configuration | Lines with a secret |
|---|---|
| Shipped configuration | `HttpForwarder[9] Proxying to …`, one per proxied request |
| Forwarder category at `Warning` | none, including on connection failures (`HttpForwarder[48]` has host and port only) |
| Same, with `Logging__LogLevel__Default=Debug` | none |
| Same, with `Logging__LogLevel__Default` and `…__Microsoft.AspNetCore` at `Trace` | `Microsoft.AspNetCore.Hosting.Diagnostics[1]` and `[2]` (request start and finish) |
| Same, with `Logging__Console__LogLevel__Default=Information` | the forwarder and the hosting diagnostics |

The last row follows from .NET's filter selection: rules of a specific provider win over every provider-less rule,
however specific the category.

Other places that read the query string do not log it: `HttpsRedirectionMiddleware` (`Location` header),
`DefaultResponseWriter` (`$request_uri` in the response), `ForwardedHeadersTransform` (`X-Original-URI` sent to the
backend). OpenTelemetry is registered for metrics only, so there are no trace attributes.

## Goals / Non-Goals

**Goals:**
- No query-string credential in the logs with the shipped configuration.
- Access-log `Query` and `Referer` usable without exposing well-known credentials.

**Non-Goals:**
- Credentials in the path, in a URL fragment, or in the user-info part of a `Referer`.
- Filtering logs an operator explicitly makes more verbose (documented instead).
- Turning the built-in masking off, or masking by value pattern.
- Changing what is sent to the backend or the client.

## Decisions

### D1 — Forwarder category at `Warning` in `appsettings.json`
Only `Yarp.ReverseProxy.Forwarder.HttpForwarder`, so YARP's other information logs (destination health) stay.
Because the category is specific, an operator who changes `Logging__LogLevel__Default` or `…__Yarp` does not
re-enable the line by accident, but can do so on purpose with the exact category.

Alternative rejected: `AddFilter` in code. It has the same limit with provider-specific rules, and it would be
invisible in the configuration and harder to override.

### D2 — Built-in names in code, operator names added
The built-in list is a constant in the masking type, not the default value of the option: the configuration binder
appends to a non-empty array default, and a documented "in addition to" rule must not depend on that quirk.
`AccessLogOptions.MaskedQueryParameters` defaults to empty; blank entries are ignored.

Built-in names: `apikey`, `api_key`, `api-key`, `x-api-key`, `token`, `access_token`, `refresh_token`, `id_token`,
`auth_token`, `x-plex-token`, `client_secret`, `secret`, `password`, `passwd`, `pwd`, `sig`, `signature`,
`x-amz-signature`, `x-amz-security-token`.

Left out because they are often harmless and useful in logs: `key`, `code`, `state`, `session`. An operator can add
them.

### D3 — Matching and output
- The query is split on `&` and each part on its first `=`. The name is percent-decoded (`+` as a space), then
  compared case-insensitively and in full: `ApiKey` and `%61pikey` match, `tokenizer` does not.
- The value becomes the fixed text `***`, whatever its length. The name is written as received. A part without `=`,
  or with an empty value, is unchanged.
- Other parts keep their exact bytes and order. When nothing is masked, the same string instance is returned.
- For `Referer`, the query is what lies between the first `?` and the next `#`; the value need not be a valid URI.
- Masking runs before `AccessLogFields.Escape`, so escaping cannot hide a name.

### D4 — Cost
The set of names is built once (`FrozenSet`, ordinal case-insensitive). The catalog is built only when
`AccessLog:Fields` is set, so the default access-log line pays nothing.

## Risks / Trade-offs

- [An unknown credential name is logged] → Only when `Query` or `Referer` is selected; the docs say to add the name.
- [A provider-specific level or `Microsoft.AspNetCore` at `Information` brings full URLs back] → Documented as a
  warning next to the new key, with the category to keep at `Warning`.
- [An operator replaces the shipped `appsettings.json`] → Same warning.
- [Someone relied on `Proxying to …`] → The access log gives the same facts with `ClusterId` and `Destination`.
