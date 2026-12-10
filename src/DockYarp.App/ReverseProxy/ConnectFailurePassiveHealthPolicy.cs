namespace DockYarp.App.ReverseProxy;

using System;

using Microsoft.AspNetCore.Http;

using Yarp.ReverseProxy.Health;
using Yarp.ReverseProxy.Model;

/// <summary>Passive health policy that excludes a destination as soon as a connection to it cannot be established.</summary>
/// <remarks>
/// nginx-proxy parity: nginx marks an upstream server down after one connect error (<c>max_fails=1</c>) for
/// <c>fail_timeout=10s</c>. YARP's built-in <c>TransportFailureRate</c> policy only judges a destination after at
/// least 10 requests per detection window, so it never reacts on low-traffic deployments. Any other outcome —
/// including a backend <c>5xx</c> — leaves the destination's health untouched.
/// </remarks>
/// <param name="healthUpdater">YARP's destination health updater.</param>
public sealed class ConnectFailurePassiveHealthPolicy(IDestinationHealthUpdater healthUpdater) : IPassiveHealthCheckPolicy
{
    /// <summary>The policy name referenced from cluster configuration.</summary>
    public const string PolicyName = "DockYarpConnectFailure";

    /// <summary>The exclusion period used when the cluster does not set one (nginx's <c>fail_timeout</c>).</summary>
    public static readonly TimeSpan DefaultReactivationPeriod = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public string Name => PolicyName;

    /// <inheritdoc/>
    public void RequestProxied(HttpContext context, ClusterState cluster, DestinationState destination)
    {
        ArgumentNullException.ThrowIfNull(cluster);

        if (!ConnectFailure.IsConnectFailure(context))
        {
            return;
        }

        TimeSpan reactivation = cluster.Model.Config.HealthCheck?.Passive?.ReactivationPeriod ?? DefaultReactivationPeriod;
        healthUpdater.SetPassive(cluster, destination, DestinationHealth.Unhealthy, reactivation);
    }
}
