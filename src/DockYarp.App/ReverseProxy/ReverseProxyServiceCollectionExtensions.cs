namespace DockYarp.App.ReverseProxy;

using DockYarp.Core.Interfaces;
using DockYarp.Core.Stores;

using Microsoft.AspNetCore.Routing.Matching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Health;
using Yarp.ReverseProxy.SessionAffinity;
using Yarp.ReverseProxy.Transforms;

/// <summary>Registers the YARP reverse proxy driven from the routing store.</summary>
internal static class ReverseProxyServiceCollectionExtensions
{
    /// <summary>Adds the in-memory YARP proxy, forwarded-header transforms, store bridge, and request limits.</summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">Configuration source for the global request body-size limit.</param>
    /// <param name="xForwardedAction">Action applied to the <c>X-Forwarded-*</c> headers.</param>
    /// <returns>The same service collection for chaining.</returns>
    public static IServiceCollection AddDockYarpReverseProxy(
        this IServiceCollection services,
        IConfiguration configuration,
        ForwardedTransformActions xForwardedAction)
    {
        services.AddSingleton<IRouteConfigStore, RouteConfigStore>();
        services.AddSingleton<ISessionAffinityPolicy, ClientIpHashSessionAffinityPolicy>();
        services.AddSingleton<IPassiveHealthCheckPolicy, ConnectFailurePassiveHealthPolicy>();
        services.AddSingleton<ConnectFailoverMiddleware>();
        services.AddSingleton<NoDestinationMiddleware>();
        services.AddReverseProxy()
            .LoadFromMemory([], [])
            .AddTransforms(context => ForwardedHeadersTransform.Apply(context, xForwardedAction));
        services.AddHostedService<YarpConfigBridge>();
        services.AddSingleton(RequestBodySizeOptions.FromConfiguration(configuration));
        services.AddSingleton<RequestBodySizeMiddleware>();

        // Endpoint-selector policies for host and path forms YARP cannot match natively (trailing wildcard, regex).
        services.AddSingleton<MatcherPolicy, DockYarpHostMatcherPolicy>();
        services.AddSingleton<MatcherPolicy, DockYarpPathMatcherPolicy>();
        return services;
    }
}
