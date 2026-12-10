---
id: fix-acme-unknown-challenge-types
capability: tls-acme
agent: AG-AT
tier: A-structural
priority: high
nginx-proxy: (internal finding — first real-server deployment, 2026-12-09; acme.sh in acme-companion is unaffected)
provenance: 2026-12-09 first deployment on a real server against Let's Encrypt staging — every certificate order failed
status: backlog
---

## Why
No certificate can be obtained at all. Against Let's Encrypt staging, every order fails while reading the
authorization:

```
JSON deserialization for type 'DockYarp.Tls.Acme.AcmeChallenge' was missing required properties including: 'token'
```

The authorization lists a challenge type that carries no `token` field (most likely the new `dns-persist-01`
type Let's Encrypt is rolling out, staging first — not yet confirmed from the raw payload). RFC 8555 lets a CA offer
challenge types a client does not know, and the client must just skip them. Production will break the same way once
the CA turns the type on there, so this is urgent even for operators who only use production.

## Current state
- `src/DockYarp.Tls/Acme/AcmeChallenge.cs` declares `Token` as `required string`.
  `src/DockYarp.Tls/Acme/AcmeAuthorization.cs` deserializes **every** offered challenge, so one token-less entry
  rejects the whole authorization before any challenge is chosen.
- `src/DockYarp.Tls/AcmeClient.cs` (~L99 / ~L115) picks the challenge with
  `Challenges.First(c => c.Type == "http-01" / "dns-01")`. If the type is missing, the error is a bare
  `InvalidOperationException`, not an actionable message.

## Proposed change (sketch)
- Make `AcmeChallenge.Token` nullable (`string?`), and check the other challenge fields (`url`, `type`) against
  RFC 8555 §8 the same way. Only the fields every challenge carries stay `required`.
- In `AcmeClient`, pick the challenge by type **and** non-empty token. If none matches, throw a clear error
  (e.g. "CA offered no usable http-01 challenge for <host>; offered: <types>") that the existing
  transient/persistent failure logging can surface.
- Unit test: an authorization JSON with an extra token-less challenge (e.g. `dns-persist-01`) next to `http-01` /
  `dns-01` deserializes, and the right challenge is used. A second test covers an authorization with no usable
  challenge, which must produce the clear error.
- Capture a real staging authorization payload, with the account and identifiers redacted, as the test fixture,
  so the fixture matches what the CA actually sends.

## Acceptance criteria (→ scenarios)
- **WHEN** an authorization offers a challenge type DockYarp does not know (including one without a `token`)
  **THEN** that challenge is ignored and provisioning continues with the configured `http-01` / `dns-01`
  challenge.
- **WHEN** an authorization offers no challenge of the configured type **THEN** provisioning of that host fails
  with an error naming the host, the wanted type and the offered types, and other hosts are unaffected.

## Notes / risks / references
- Blocking: until this lands, neither `acme-provision-on-route-change` nor its workaround (a shorter
  `Tls:CheckInterval`) yields any certificate.
- Check that the AOT/trim warning budget does not move (`AcmeJsonContext` source-gen; nullable change only).
- Refs: RFC 8555 §7.1.4 (authorization objects), §8 (challenges).
