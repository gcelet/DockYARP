namespace DockYarp.Tls.Acme;

/// <summary>A challenge selected by <see cref="AcmeChallengeSelector"/>, with its token guaranteed present.</summary>
/// <param name="Url">URL to POST to, triggering CA-side validation.</param>
/// <param name="Token">The challenge token, never null or empty.</param>
internal readonly record struct AcmeUsableChallenge(string Url, string Token);
