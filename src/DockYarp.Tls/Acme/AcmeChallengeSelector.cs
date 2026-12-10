namespace DockYarp.Tls.Acme;

using System;

/// <summary>Picks the challenge DockYarp will answer from an ACME authorization (RFC 8555 §7.1.4, §8).</summary>
/// <remarks>Kept apart from <see cref="AcmeClient"/>, which only runs against a live CA, so the selection rule
/// stays unit-testable. Challenge types DockYarp does not support are ignored, as RFC 8555 expects of a
/// client; a challenge of the wanted type without a token is unusable and is skipped too.</remarks>
internal static class AcmeChallengeSelector
{
    /// <summary>Selects the first offered challenge of <paramref name="challengeType"/> that carries a token.</summary>
    /// <param name="authorization">The authorization whose challenges are inspected.</param>
    /// <param name="challengeType">The wanted challenge type (<c>http-01</c> or <c>dns-01</c>).</param>
    /// <param name="host">The host being provisioned, used only in the error message.</param>
    /// <returns>The selected challenge's URL and token.</returns>
    /// <exception cref="InvalidOperationException">No usable challenge of the wanted type is offered.</exception>
    internal static AcmeUsableChallenge Select(AcmeAuthorization authorization, string challengeType, string host)
    {
        ArgumentNullException.ThrowIfNull(authorization);

        AcmeChallenge? challenge = Array.Find(
            authorization.Challenges,
            c => string.Equals(c.Type, challengeType, StringComparison.Ordinal) && !string.IsNullOrEmpty(c.Token));

        if (challenge?.Token is { Length: > 0 } token)
        {
            return new AcmeUsableChallenge(challenge.Url, token);
        }

        throw new InvalidOperationException(
            $"CA offered no usable {challengeType} challenge for '{host}' (offered: {DescribeOffered(authorization.Challenges)}).");
    }

    private static string DescribeOffered(AcmeChallenge[] challenges)
    {
        if (challenges.Length == 0)
        {
            return "none";
        }

        string[] types = new string[challenges.Length];
        for (int i = 0; i < challenges.Length; i++)
        {
            types[i] = challenges[i].Type;
        }

        return string.Join(", ", types);
    }
}
