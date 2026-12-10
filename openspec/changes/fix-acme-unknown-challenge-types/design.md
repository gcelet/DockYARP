## Context

See `proposal.md` - Why. `AcmeAuthorization.Challenges` (`src/DockYarp.Tls/Acme/AcmeAuthorization.cs`) is
deserialized through the source-generated `AcmeJsonContext`; every element must satisfy `AcmeChallenge`'s `required`
members, so a single token-less entry throws a `JsonException` for the whole authorization.
`AcmeClient.CompleteHttpChallengeAsync` / `CompleteDnsChallengeAsync` then select with
`authorization.Challenges.First(c => c.Type == "...")`. `AcmeClient` itself is integration-only (it does the live
network exchange), so selection logic inside it cannot be unit-tested today.

RFC 8555 §8: every challenge object has `type`, `url` and `status`; `token` is defined by the individual challenge
types (§8.3 http-01, §8.4 dns-01), not by the base object. `dns-persist-01` (IETF draft) carries no token, only
issuer domain names.

## Goals / Non-Goals

**Goals:**
- Read any authorization a conformant CA returns, whatever challenge types it lists.
- Pick the configured challenge deterministically and fail per host with an actionable message when it is absent.

**Non-Goals:**
- Supporting `dns-persist-01` or `tls-alpn-01` as challenge types — out of scope; they are just ignored.
- Falling back from `dns-01` to `http-01` (or the reverse) when the configured type is missing — silently switching
  validation method would surprise operators (e.g. wildcards need DNS-01, firewalled hosts need DNS-01).
- Changing the provisioning service's retry/backoff behavior on failure.

## Decisions

**`Token` becomes `string?`; `Type` and `Url` stay `required`.** These are exactly the fields DockYarp reads and RFC
8555 mandates on every challenge. `status` is not modeled today and stays unmodeled. Unknown JSON members are already
ignored by System.Text.Json by default, so no further contract change is needed.

**Selection in a dedicated `internal static class AcmeChallengeSelector`.** Same pattern as `AcmeRetryAfter`: keeps
`AcmeClient` integration-only while making the rule unit-testable through `InternalsVisibleTo`. API:
`AcmeUsableChallenge Select(AcmeAuthorization authorization, string challengeType, string host)`, where
`AcmeUsableChallenge` is a small `readonly record struct (string Url, string Token)`: the nullable token is resolved
in one place, so callers never need a `Token!` null-forgiving operator.
Type comparison is `StringComparison.Ordinal` (ACME type strings are case-sensitive tokens).

**Error type and message.** Throws `InvalidOperationException` (what the provisioning service already logs per host)
with: `CA offered no usable {type} challenge for '{host}' (offered: {comma-separated types, or "none"}).` A challenge
of the right type but without a token counts as "not usable" and is listed among the offered types.

## Risks / Trade-offs

- **[Risk]** A CA sends an `http-01` challenge with an empty token (malformed). → It is treated as unusable and the
  clear error is raised instead of an obscure failure later in key-authorization computation.
- **[Risk]** The real staging payload is not available as a fixture. → The test fixture follows RFC 8555 and the
  `dns-persist-01` draft shape (`type`, `url`, `status`, `issuer-domain-names`, no `token`), which is the shape that
  triggers the bug regardless of the exact type name.
