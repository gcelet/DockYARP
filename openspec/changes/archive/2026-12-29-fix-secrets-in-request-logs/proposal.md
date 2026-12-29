# Proposal

## Why

Many applications accept a credential in the query string (`?apikey=…`, `?access_token=…`). DockYarp writes such
values to its logs, which are often shipped to other tools and kept for a long time. Two paths leak:

- **On by default.** YARP's forwarder logs `Proxying to <url>` at Information with the full query string. The
  shipped `appsettings.json` sets no level for that category, so `Default: Information` applies. Reproduced on the
  real application: every proxied request with `?apikey=…` writes the key in clear.
- **Opt-in.** The access log's `Query` and `Referer` fields are written as received. The default access-log line
  has no query string.

## What Changes

- **Stop the default leak.** The shipped configuration sets the forwarder's log category
  (`Yarp.ReverseProxy.Forwarder.HttpForwarder`) to `Warning`. Forwarding errors are still logged; the per-request
  `Proxying to …` line is not.
- **Mask sensitive query parameters in the access log.** In `Query` and `Referer`, the value of a sensitive
  parameter becomes `***`; its name and every other parameter are kept. The built-in list covers common credential
  names.
- **New key `AccessLog:MaskedQueryParameters`** (default: none): parameter names masked in addition to the
  built-in ones.
- Docs: the new key, the masking, and the log-level settings that would bring the leak back.

## Capabilities

### New Capabilities

_None._

### Modified Capabilities

- `admin-api`: new requirements for credentials in the default logs and for access-log query masking.
  `Access-log control-character escaping` no longer says that every other value is logged exactly as received.

## Impact

- **Code**: `src/DockYarp.App/appsettings.json`; `src/DockYarp.App/Observability/` (`AccessLogOptions`,
  `AccessLogFields`, `AccessLogMiddleware`, a new masking type). No other project changes, no new dependency.
- **Tests**: `tests/DockYarp.IntegrationTests`.
- **Behavior**: the `Proxying to …` lines disappear from the default logs; an operator who wants them back sets
  the category to `Information`. Operators who selected `Query` or `Referer` see `***` for sensitive values.
- **Already written logs are not cleaned**: operators should rotate keys that may have been logged.
