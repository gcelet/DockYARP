namespace DockYarp.App.ReverseProxy;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

/// <summary>Maps the YARP reverse proxy with DockYarp's proxy pipeline.</summary>
internal static class ReverseProxyEndpointExtensions
{
    /// <summary>Maps the reverse proxy: YARP's default pipeline plus connect failover and the answer of an empty cluster.</summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>The proxy endpoint convention builder.</returns>
    /// <remarks>
    /// <see cref="ConnectFailoverMiddleware"/> sits before load balancing so each retry re-selects a destination,
    /// and passive health runs inside every attempt so a destination refusing connections is excluded at once.
    /// </remarks>
    public static ReverseProxyConventionBuilder MapDockYarpReverseProxy(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapReverseProxy(static proxyPipeline =>
        {
            proxyPipeline.UseMiddleware<NoDestinationMiddleware>();
            proxyPipeline.UseSessionAffinity();
            proxyPipeline.UseMiddleware<ConnectFailoverMiddleware>();
            proxyPipeline.UseLoadBalancing();
            proxyPipeline.UsePassiveHealthChecks();
        });
}
