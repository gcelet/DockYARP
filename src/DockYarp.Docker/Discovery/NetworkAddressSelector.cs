namespace DockYarp.Docker.Discovery;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Selects the container IP to forward to among its Docker networks.</summary>
/// <remarks>Pure and side-effect free so it can be unit tested without a Docker daemon.</remarks>
public static class NetworkAddressSelector
{
    // Swarm's routing-mesh network; its IP is not routable for direct proxying, so it is never auto-selected.
    private const string IngressNetwork = "ingress";

    /// <summary>Chooses the address from the container's networks.</summary>
    /// <param name="networkAddresses">Map of network name to the container's addresses (both families) on that network (may be empty).</param>
    /// <param name="requestedNetwork">Network the container itself asks for, or <see langword="null"/>.</param>
    /// <param name="preferredNetwork">Network to prefer when the container is attached to it, or <see langword="null"/>.</param>
    /// <param name="proxyNetworks">Networks the proxy is attached to; when non-empty, only shared networks are usable.</param>
    /// <param name="preference">Which address family to prefer within the chosen network.</param>
    /// <returns>
    /// The requested network when usable; otherwise the preferred network when the container has an address on it;
    /// otherwise the first usable network by ordinal name, skipping <c>ingress</c>. Within the chosen network the
    /// <paramref name="preference"/> family is returned, falling back to the other family when it is absent.
    /// </returns>
    public static NetworkSelection Select(
        IReadOnlyDictionary<string, NetworkAddresses> networkAddresses,
        string? requestedNetwork,
        string? preferredNetwork,
        IReadOnlyCollection<string> proxyNetworks,
        AddressFamilyPreference preference)
    {
        ArgumentNullException.ThrowIfNull(networkAddresses);
        ArgumentNullException.ThrowIfNull(proxyNetworks);

        // With the proxy's own networks known, only a shared network is reachable; a backend sharing none is
        // left without an address (skipped later) rather than pointed at an unreachable IP.
        HashSet<string> reachable = new(proxyNetworks, StringComparer.Ordinal);
        bool IsReachable(string network) => reachable.Count == 0 || reachable.Contains(network);

        string[] usable =
        [
            .. networkAddresses
                .Where(pair => Pick(pair.Value, preference) is not null
                    && !string.Equals(pair.Key, IngressNetwork, StringComparison.OrdinalIgnoreCase)
                    && IsReachable(pair.Key))
                .Select(static pair => pair.Key)
                .Order(StringComparer.Ordinal),
        ];

        // The container's own choice is checked for reachability, unlike the operator's global preference.
        if (requestedNetwork is not null
            && IsReachable(requestedNetwork)
            && AddressOn(requestedNetwork) is { } requestedIp)
        {
            return new NetworkSelection(requestedNetwork, requestedIp, NetworkChoice.Container, usable);
        }

        if (preferredNetwork is { Length: > 0 } && AddressOn(preferredNetwork) is { } preferredIp)
        {
            return new NetworkSelection(preferredNetwork, preferredIp, NetworkChoice.Global, usable);
        }

        return usable switch
        {
            [] => NetworkSelection.None,
            [string only] => new NetworkSelection(only, AddressOn(only), NetworkChoice.Unambiguous, usable),
            [string first, ..] => new NetworkSelection(first, AddressOn(first), NetworkChoice.Guess, usable),
        };

        string? AddressOn(string network) =>
            networkAddresses.TryGetValue(network, out NetworkAddresses addresses) ? Pick(addresses, preference) : null;
    }

    // Return the preferred family's address, falling back to the other family; null when the network has neither.
    private static string? Pick(NetworkAddresses address, AddressFamilyPreference preference) =>
        preference == AddressFamilyPreference.Ipv6
            ? First(address.Ipv6, address.Ipv4)
            : First(address.Ipv4, address.Ipv6);

    private static string? First(string? preferred, string? other)
    {
        if (preferred is { Length: > 0 })
        {
            return preferred;
        }

        return other is { Length: > 0 } ? other : null;
    }
}
