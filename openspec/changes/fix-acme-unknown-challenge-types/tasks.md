## 1. Challenge model (AG-AT)

- [x] 1.1 `src/DockYarp.Tls/Acme/AcmeChallenge.cs`: make `Token` `string?` (drop `required`), update its XML doc
  (token-based types only); keep `Type` and `Url` `required`; fix the `Type` summary (any CA-offered type, not only
  `http-01` / `dns-01`). A `<remarks>` records why `token` is optional.
- [x] 1.2 Unit test `AcmeHttpClientTests.GetAuthorization_WithAnUnknownTokenlessChallenge_StillDeserializes`: an
  authorization JSON with `http-01`, `dns-01` and a token-less `dns-persist-01` challenge (draft shape, with
  `issuer-domain-names`) deserializes through `AcmeJsonContext` via `AcmeHttpClient.GetAuthorizationAsync`.

## 2. Challenge selection (AG-AT)

- [x] 2.1 Added `internal static class AcmeChallengeSelector` (`Acme/AcmeChallengeSelector.cs`) and
  `internal readonly record struct AcmeUsableChallenge(string Url, string Token)` (`Acme/AcmeUsableChallenge.cs`,
  one type per file). Uses `Array.Find` rather than a `foreach`/`if` (Sonar S3267) or LINQ.
- [x] 2.2 `AcmeClient.cs`: both challenge paths use the selector; `CompleteHttpChallengeAsync` now takes the host (for
  the error message); `System.Linq` using removed.
- [x] 2.3 5 unit tests in `AcmeChallengeSelectorTests.cs`: unknown token-less type ignored (http-01 chosen); dns-01
  chosen among four types; wanted type absent → exact message with host, wanted and offered types; wanted type with
  an empty token → treated as absent; no challenges → "none".

## 3. Docs (AG-AT)

- [x] 3.1 `docs/tls-acme.md` "Client maintenance & security": new "Unknown challenge types" paragraph. No label,
  env var or config key changed, and `docs-site/content/en/docs/` has no challenge-type behavior text to update
  (only the `DOCKYARP_ACME_CHALLENGE` row in `configuration.md`, still accurate).

## 4. Verification

- [x] 4.1 `dotnet build DockYarp.slnx`: 0 errors (only the pre-existing ASPIRE010 warning).
  `dotnet test DockYarp.slnx --filter "TestCategory!=EndToEnd"`: 41+151+51+126+151 = 520 tests, 0 failures
  (`DockYarp.Tls.Tests` +6).
- [x] 4.2 `openspec validate fix-acme-unknown-challenge-types --strict` passes.
