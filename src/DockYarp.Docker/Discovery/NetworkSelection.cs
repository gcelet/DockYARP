namespace DockYarp.Docker.Discovery;

using System.Collections.Generic;

/// <summary>The outcome of choosing the network a container is reached on.</summary>
/// <param name="Network">The chosen network, or <see langword="null"/> when none is usable.</param>
/// <param name="Address">The container's address on it, or <see langword="null"/> when none is usable.</param>
/// <param name="Choice">What decided.</param>
/// <param name="Usable">The networks that could have been used, by name.</param>
public sealed record NetworkSelection(
    string? Network, string? Address, NetworkChoice Choice, IReadOnlyList<string> Usable)
{
    /// <summary>Gets the selection of a container that has no network to choose from.</summary>
    public static NetworkSelection None { get; } = new(null, null, NetworkChoice.Unambiguous, []);

    /// <summary>Describes what the operator should know about this choice.</summary>
    /// <param name="requestedNetwork">The network the container asked for, or <see langword="null"/>.</param>
    /// <returns>The message, or <see langword="null"/> when there is nothing to report.</returns>
    public string? Describe(string? requestedNetwork)
    {
        if (requestedNetwork is { Length: > 0 } && Choice != NetworkChoice.Container)
        {
            string usable = Usable.Count > 0 ? string.Join(", ", Usable) : "none";
            string outcome = Network is null ? string.Empty : $"; using '{Network}' instead";
            return $"DOCKYARP_NETWORK '{requestedNetwork}' is not usable (usable: {usable}){outcome}.";
        }

        return Choice == NetworkChoice.Guess
            ? $"reachable on several networks ({string.Join(", ", Usable)}); using '{Network}', the first by name. "
                + "Set DOCKYARP_NETWORK on the container, or Docker:PreferredNetwork, to choose."
            : null;
    }
}
