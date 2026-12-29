namespace DockYarp.App.ReverseProxy;

using System;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;

using Yarp.ReverseProxy.Model;

/// <summary>Answers <c>503</c> with <c>Retry-After</c> when the matched cluster has no destination.</summary>
/// <remarks>
/// That is a host whose containers are all starting or unhealthy. Destinations that exist but are out of rotation
/// after a connection failure are left to YARP.
/// </remarks>
public sealed class NoDestinationMiddleware : IMiddleware
{
    // Discovery follows health events within seconds, so the client only waits for Docker's next probe.
    private const string RetryAfterSeconds = "10";

    /// <inheritdoc />
    public Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);

        if (context.Features.Get<IReverseProxyFeature>() is not { AllDestinations.Count: 0 })
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.RetryAfter = RetryAfterSeconds;
        return Task.CompletedTask;
    }
}
