namespace DockYarp.App.ReverseProxy;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Model;

/// <summary>Proxy-pipeline middleware that forwards a request to another destination when the connection fails.</summary>
/// <remarks>
/// nginx-proxy parity with <c>proxy_next_upstream error</c>: when the selected destination cannot be connected to,
/// the backend never saw the request, so it is forwarded again to another available destination of the cluster —
/// each destination at most once. It must sit <em>before</em> <c>UseLoadBalancing</c> in the proxy pipeline so that
/// each attempt re-runs destination selection (and passive health) on the narrowed candidate list. A request whose
/// body was already (partly) read, or whose response has started, is never retried.
/// </remarks>
/// <param name="logger">Logger for failover warnings.</param>
public sealed partial class ConnectFailoverMiddleware(ILogger<ConnectFailoverMiddleware> logger) : IMiddleware
{
    /// <inheritdoc/>
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        IReverseProxyFeature? proxy = context.Features.Get<IReverseProxyFeature>();
        if (proxy is null)
        {
            await next(context);
            return;
        }

        Stream originalBody = context.Request.Body;
        ReadTrackingStream? trackedBody = CanHaveBody(context) ? new ReadTrackingStream(originalBody) : null;
        if (trackedBody is not null)
        {
            context.Request.Body = trackedBody;
        }

        try
        {
            await ForwardWithFailoverAsync(context, next, proxy, trackedBody);
        }
        finally
        {
            context.Request.Body = originalBody;
        }
    }

    /// <summary>Selects the destinations still worth trying after the given ones failed to connect.</summary>
    /// <param name="available">The cluster's currently available destinations.</param>
    /// <param name="tried">Destinations already attempted for this request.</param>
    /// <returns>The available destinations not yet tried, in their original order.</returns>
    /// <remarks>Runs only after a connect failure, never on the normal forwarding path, so LINQ is acceptable.</remarks>
    public static IReadOnlyList<DestinationState> RemainingDestinations(
        IReadOnlyList<DestinationState> available,
        IReadOnlyCollection<DestinationState> tried)
    {
        ArgumentNullException.ThrowIfNull(available);
        ArgumentNullException.ThrowIfNull(tried);

        // DestinationState does not override Equals, so Contains compares by reference (one state per destination).
        return available.Where(destination => !tried.Contains(destination)).ToList();
    }

    // Body-less requests (the vast majority) get no wrapper, so the common path allocates nothing extra.
    private static bool CanHaveBody(HttpContext context) =>
        context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody ?? context.Request.ContentLength > 0;

    private static bool ShouldRetry(HttpContext context, ReadTrackingStream? trackedBody) =>
        !context.Response.HasStarted
        && !context.RequestAborted.IsCancellationRequested
        && trackedBody is not { HasRead: true }
        && ConnectFailure.IsConnectFailure(context);

    // Cluster-level candidates, not proxy.AvailableDestinations: session affinity may have narrowed the latter to
    // the very destination that just failed.
    private static IReadOnlyList<DestinationState> ClusterCandidates(IReverseProxyFeature proxy) =>
        proxy.Route.Cluster?.DestinationsState.AvailableDestinations ?? proxy.AllDestinations;

    private async Task ForwardWithFailoverAsync(
        HttpContext context,
        RequestDelegate next,
        IReverseProxyFeature proxy,
        ReadTrackingStream? trackedBody)
    {
        List<DestinationState>? tried = null;
        int attempt = 0;
        while (true)
        {
            attempt++;
            await next(context);

            if (!ShouldRetry(context, trackedBody) || proxy.ProxiedDestination is not { } failed)
            {
                return;
            }

            tried ??= [];
            tried.Add(failed);
            IReadOnlyList<DestinationState> remaining = RemainingDestinations(ClusterCandidates(proxy), tried);
            if (remaining.Count == 0)
            {
                return;
            }

            LogFailover(logger, failed.DestinationId, proxy.Cluster.Config.ClusterId, attempt);
            proxy.AvailableDestinations = remaining;
            context.Features.Set<IForwarderErrorFeature>(null);
            context.Response.StatusCode = StatusCodes.Status200OK;
        }
    }

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Connection to destination {DestinationId} of cluster {ClusterId} failed; retrying on another destination (attempt {Attempt})")]
    private static partial void LogFailover(ILogger logger, string destinationId, string clusterId, int attempt);
}
