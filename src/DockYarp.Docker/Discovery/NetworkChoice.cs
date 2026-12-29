namespace DockYarp.Docker.Discovery;

/// <summary>What decided the Docker network a container is reached on.</summary>
public enum NetworkChoice
{
    /// <summary>At most one network was usable, so there was nothing to decide.</summary>
    Unambiguous,

    /// <summary>The container's own <c>DOCKYARP_NETWORK</c>.</summary>
    Container,

    /// <summary>The global <c>Docker:PreferredNetwork</c>.</summary>
    Global,

    /// <summary>Several networks were usable and no setting decided: the first by name was taken.</summary>
    Guess,
}
