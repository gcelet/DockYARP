namespace DockYarp.Tls.Tests;

using System;

using AwesomeAssertions;

using DockYarp.Tls.Acme;

/// <summary>Tests for <see cref="AcmeChallengeSelector"/>: unknown or token-less challenge types offered by the
/// CA are ignored, and a missing configured type fails with an actionable message.</summary>
public sealed class AcmeChallengeSelectorTests
{
    private const string Host = "app.example.com";

    [Test]
    public void Select_IgnoresAnUnknownTokenlessType_AndPicksHttp01()
    {
        AcmeAuthorization authorization = Authorization(
            Challenge("dns-persist-01", token: null),
            Challenge("http-01", "tok-http"));

        AcmeUsableChallenge selected = AcmeChallengeSelector.Select(authorization, "http-01", Host);

        selected.Should().Be(new AcmeUsableChallenge("https://acme.example/chall/http-01", "tok-http"));
    }

    [Test]
    public void Select_PicksDns01AmongSeveralOfferedTypes()
    {
        AcmeAuthorization authorization = Authorization(
            Challenge("http-01", "tok-http"),
            Challenge("tls-alpn-01", "tok-alpn"),
            Challenge("dns-01", "tok-dns"),
            Challenge("dns-persist-01", token: null));

        AcmeUsableChallenge selected = AcmeChallengeSelector.Select(authorization, "dns-01", Host);

        selected.Token.Should().Be("tok-dns");
    }

    [Test]
    public void Select_WhenTheWantedTypeIsNotOffered_ThrowsNamingHostWantedAndOfferedTypes()
    {
        AcmeAuthorization authorization = Authorization(
            Challenge("http-01", "tok-http"),
            Challenge("dns-persist-01", token: null));

        Action act = () => AcmeChallengeSelector.Select(authorization, "dns-01", Host);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("CA offered no usable dns-01 challenge for 'app.example.com' (offered: http-01, dns-persist-01).");
    }

    [Test]
    public void Select_WhenTheWantedTypeHasNoToken_TreatsItAsNotOffered()
    {
        AcmeAuthorization authorization = Authorization(Challenge("http-01", token: ""));

        Action act = () => AcmeChallengeSelector.Select(authorization, "http-01", Host);

        act.Should().Throw<InvalidOperationException>().WithMessage("*no usable http-01*(offered: http-01)*");
    }

    [Test]
    public void Select_WithNoChallengesAtAll_ReportsNone()
    {
        Action act = () => AcmeChallengeSelector.Select(Authorization(), "http-01", Host);

        act.Should().Throw<InvalidOperationException>().WithMessage("*(offered: none)*");
    }

    private static AcmeAuthorization Authorization(params AcmeChallenge[] challenges) =>
        new() { Status = "pending", Challenges = challenges };

    private static AcmeChallenge Challenge(string type, string? token) =>
        new() { Type = type, Url = $"https://acme.example/chall/{type}", Token = token };
}
