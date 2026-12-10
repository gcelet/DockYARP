namespace DockYarp.App.Observability;

/// <summary>Endpoint metadata marking an endpoint whose requests are never access-logged.</summary>
/// <remarks>
/// Exclusion follows the endpoint that served the request, not its path: the same path on another host may be
/// proxied to a backend, and that traffic must stay in the access log.
/// </remarks>
public sealed class AccessLogExclusion
{
    private AccessLogExclusion()
    {
    }

    /// <summary>Gets the shared marker instance.</summary>
    public static AccessLogExclusion Instance { get; } = new();
}
