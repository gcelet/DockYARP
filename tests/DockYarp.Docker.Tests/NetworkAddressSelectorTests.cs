namespace DockYarp.Docker.Tests;

using System;
using System.Collections.Generic;

using AwesomeAssertions;

using DockYarp.Docker.Discovery;

/// <summary>Tests for <see cref="NetworkAddressSelector"/>.</summary>
public sealed class NetworkAddressSelectorTests
{
    private const AddressFamilyPreference Ipv4 = AddressFamilyPreference.Ipv4;
    private const AddressFamilyPreference Ipv6 = AddressFamilyPreference.Ipv6;

    /// <summary>The preferred network's IP is used when the container is attached to it.</summary>
    [Test]
    public void PreferredNetworkIsUsed()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("frontend", "10.0.1.2"), ("backend", "10.0.2.2"));

        AddressOf(networks, "backend", [], Ipv4).Should().Be("10.0.2.2");
    }

    /// <summary>The Swarm ingress network is skipped when no preferred network is set.</summary>
    [Test]
    public void IngressIsSkipped()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("ingress", "10.0.0.5"), ("app", "10.0.1.5"));

        AddressOf(networks, null, [], Ipv4).Should().Be("10.0.1.5");
    }

    /// <summary>Without a preferred network, selection is deterministic (ordinal by network name).</summary>
    [Test]
    public void SelectionIsDeterministic()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("b-net", "10.0.2.2"), ("a-net", "10.0.1.1"));

        AddressOf(networks, null, [], Ipv4).Should().Be("10.0.1.1");
    }

    /// <summary>No usable network address yields null (the caller then falls back to the container name).</summary>
    [Test]
    public void NoUsableNetworkYieldsNull()
    {
        AddressOf(
            new Dictionary<string, NetworkAddresses>(StringComparer.Ordinal), null, [], Ipv4)
            .Should().BeNull();
        AddressOf(V4(("ingress", "10.0.0.5")), null, [], Ipv4).Should().BeNull();
    }

    /// <summary>With proxy networks known, the shared (reachable) network's IP is selected among several.</summary>
    [Test]
    public void SharedReachableNetworkIsSelected()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("a-remote", "10.0.1.1"), ("shared", "10.0.9.9"));

        AddressOf(networks, null, ["shared"], Ipv4).Should().Be("10.0.9.9");
    }

    /// <summary>A backend on no network the proxy shares yields null (skipped, not routed).</summary>
    [Test]
    public void UnreachableBackendYieldsNull()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("a-remote", "10.0.1.1"), ("b-remote", "10.0.2.2"));

        AddressOf(networks, null, ["shared"], Ipv4).Should().BeNull();
    }

    /// <summary>An explicit preferred network still wins even when proxy networks are configured.</summary>
    [Test]
    public void PreferredNetworkWinsOverReachabilityFilter()
    {
        Dictionary<string, NetworkAddresses> networks = V4(("backend", "10.0.2.2"), ("shared", "10.0.9.9"));

        AddressOf(networks, "backend", ["shared"], Ipv4).Should().Be("10.0.2.2");
    }

    /// <summary>With both families present and no IPv6 preference, the IPv4 address is used.</summary>
    [Test]
    public void Ipv4IsUsedByDefault()
    {
        Dictionary<string, NetworkAddresses> networks = new(StringComparer.Ordinal)
        {
            ["app"] = new NetworkAddresses("10.0.1.5", "fd00::5"),
        };

        AddressOf(networks, null, [], Ipv4).Should().Be("10.0.1.5");
    }

    /// <summary>With both families present and IPv6 preferred, the IPv6 address is used (single family).</summary>
    [Test]
    public void Ipv6IsPreferredWhenEnabled()
    {
        Dictionary<string, NetworkAddresses> networks = new(StringComparer.Ordinal)
        {
            ["app"] = new NetworkAddresses("10.0.1.5", "fd00::5"),
        };

        AddressOf(networks, null, [], Ipv6).Should().Be("fd00::5");
    }

    /// <summary>The preferred family falls back to the other when absent (IPv6 preferred but only IPv4 present,
    /// and — symmetrically — an IPv6-only network is routable under the default IPv4 preference).</summary>
    [Test]
    public void FallsBackToTheOtherFamily()
    {
        Dictionary<string, NetworkAddresses> ipv4Only = new(StringComparer.Ordinal)
        {
            ["app"] = new NetworkAddresses("10.0.1.5", null),
        };
        Dictionary<string, NetworkAddresses> ipv6Only = new(StringComparer.Ordinal)
        {
            ["app"] = new NetworkAddresses(null, "fd00::5"),
        };

        AddressOf(ipv4Only, null, [], Ipv6).Should().Be("10.0.1.5");
        AddressOf(ipv6Only, null, [], Ipv4).Should().Be("fd00::5");
    }

    /// <summary>The container's own choice wins over the global preference and the name order.</summary>
    /// <param name="preferred">The global preferred network.</param>
    [TestCase(null)]
    [TestCase("a")]
    public void RequestedNetworkWins(string? preferred)
    {
        NetworkSelection selection = NetworkAddressSelector.Select(TwoNetworks(), "b", preferred, ["a", "b"], Ipv4);

        selection.Address.Should().Be("10.0.2.2");
        selection.Choice.Should().Be(NetworkChoice.Container);
        selection.Describe("b").Should().BeNull();
    }

    /// <summary>The container's choice is trusted when the proxy's networks are unknown.</summary>
    [Test]
    public void RequestedNetworkIsUsedWhenProxyNetworksAreUnknown() =>
        NetworkAddressSelector.Select(TwoNetworks(), "b", null, [], Ipv4).Network.Should().Be("b");

    /// <summary>A network that is unknown, has no address, or is not shared is reported, and the normal choice applies.</summary>
    /// <param name="requested">The network the container asks for.</param>
    [TestCase("typo")]
    [TestCase("no-address")]
    [TestCase("not-shared")]
    [TestCase("B")]
    public void UnusableRequestedNetworkFallsBack(string requested)
    {
        Dictionary<string, NetworkAddresses> networks = TwoNetworks();
        networks["no-address"] = new NetworkAddresses(string.Empty, null);
        networks["not-shared"] = new NetworkAddresses("10.0.3.3", null);

        NetworkSelection selection =
            NetworkAddressSelector.Select(networks, requested, null, ["a", "b", "no-address"], Ipv4);

        selection.Address.Should().Be("10.0.1.1");
        selection.Describe(requested).Should()
            .Be($"DOCKYARP_NETWORK '{requested}' is not usable (usable: a, b); using 'a' instead.");
    }

    /// <summary>With no usable network at all, the unusable request is still reported.</summary>
    [Test]
    public void UnusableRequestWithoutAlternativeIsReported()
    {
        NetworkSelection selection = NetworkAddressSelector.Select(TwoNetworks(), "a", null, ["other"], Ipv4);

        selection.Address.Should().BeNull();
        selection.Describe("a").Should().Be("DOCKYARP_NETWORK 'a' is not usable (usable: none).");
    }

    /// <summary>Several usable networks and no setting: the guess is described.</summary>
    [Test]
    public void GuessIsDescribed()
    {
        NetworkSelection selection = NetworkAddressSelector.Select(TwoNetworks(), null, null, ["a", "b"], Ipv4);

        selection.Choice.Should().Be(NetworkChoice.Guess);
        selection.Describe(null).Should().Be(
            "reachable on several networks (a, b); using 'a', the first by name. "
            + "Set DOCKYARP_NETWORK on the container, or Docker:PreferredNetwork, to choose.");
    }

    /// <summary>Nothing is reported when the global preference decides, or when only one network counts.</summary>
    [Test]
    public void DecidedChoicesAreNotReported()
    {
        Dictionary<string, NetworkAddresses> swarm = V4(("ingress", "10.0.0.5"), ("app", "10.0.1.5"));

        NetworkAddressSelector.Select(TwoNetworks(), null, "b", ["a", "b"], Ipv4).Describe(null).Should().BeNull();
        NetworkAddressSelector.Select(TwoNetworks(), null, null, ["b"], Ipv4).Describe(null).Should().BeNull();
        NetworkAddressSelector.Select(swarm, null, null, [], Ipv4).Describe(null).Should().BeNull();
        NetworkSelection.None.Describe(null).Should().BeNull();
    }

    private static Dictionary<string, NetworkAddresses> TwoNetworks() => V4(("b", "10.0.2.2"), ("a", "10.0.1.1"));

    private static string? AddressOf(
        Dictionary<string, NetworkAddresses> networks,
        string? preferred,
        IReadOnlyCollection<string> proxyNetworks,
        AddressFamilyPreference preference) =>
        NetworkAddressSelector.Select(networks, null, preferred, proxyNetworks, preference).Address;

    private static Dictionary<string, NetworkAddresses> V4(params (string Name, string Ip)[] entries)
    {
        Dictionary<string, NetworkAddresses> map = new(StringComparer.Ordinal);
        foreach ((string name, string ip) in entries)
        {
            map[name] = new NetworkAddresses(ip, null);
        }

        return map;
    }
}
