## Why

No certificate can be obtained against Let's Encrypt staging: every order fails while reading the authorization
with `JSON deserialization for type 'DockYarp.Tls.Acme.AcmeChallenge' was missing required properties including:
'token'`. The CA now offers, next to `http-01` / `dns-01`, a challenge type that carries no `token` (most likely
`dns-persist-01`, rolled out on staging first). `AcmeChallenge.Token` is `required`, so one such entry rejects the
whole authorization before any challenge is picked. RFC 8555 §7.1.4/§8 lets a CA offer challenge types a client does
not know; the client must ignore them. Production will break the same way once the CA enables the type there, so
this blocks every operator, not only staging users.

## What Changes

- `AcmeChallenge` only requires the fields every RFC 8555 challenge object carries (`type`, `url`); `token` becomes
  optional, since it is specific to the token-based types (`http-01`, `dns-01`, `tls-alpn-01`).
- Challenge selection moves out of the inline `Challenges.First(c => c.Type == ...)` calls in `AcmeClient` into a
  small, unit-testable selector: it picks the first challenge of the wanted type **with a non-empty token**, and
  ignores every other entry.
- When no usable challenge of the wanted type is offered, provisioning of that host fails with an actionable error
  naming the host, the wanted type and the offered types, instead of a bare "Sequence contains no matching element".
  Other hosts are unaffected (already guaranteed by the existing per-host failure isolation).

## Capabilities

### New Capabilities
<!-- none -->

### Modified Capabilities
- `tls-acme`: ACME authorization handling tolerates challenge types DockYarp does not know (including token-less
  ones) and reports a clear per-host error when the configured challenge type is not offered.

## Impact

- `src/DockYarp.Tls/Acme/AcmeChallenge.cs`: `Token` becomes `string?` (no longer `required`).
- New `src/DockYarp.Tls/Acme/AcmeChallengeSelector.cs` (internal static): selection + error message.
- `src/DockYarp.Tls/AcmeClient.cs`: both challenge paths use the selector.
- Tests: `tests/DockYarp.Tls.Tests/AcmeChallengeSelectorTests.cs` (new), deserialization of an authorization that
  includes a token-less challenge.
- No configuration, label or wire-format change; no user-facing doc change beyond a short note in `docs/tls-acme.md`.
- AOT/trim budget: unchanged (`AcmeJsonContext` source-gen is untouched, only a property nullability changes).
