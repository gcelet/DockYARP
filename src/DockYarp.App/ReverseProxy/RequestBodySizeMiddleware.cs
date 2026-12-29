namespace DockYarp.App.ReverseProxy;

using System.Threading.Tasks;

using DockYarp.Core.Models;
using DockYarp.Security;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

using Yarp.ReverseProxy.Forwarder;

/// <summary>Applies the effective maximum request body size before the request is proxied.</summary>
/// <remarks>
/// The route's own limit wins over the global one. Kestrel's server-wide limit is left alone, so requests that reach
/// no route (the admin API, unmatched hosts) stay limited even when uploads to backends are not.
/// </remarks>
/// <param name="routes">Route lookup used to find the request's route.</param>
/// <param name="options">The global limit.</param>
/// <param name="logger">Logger for refused bodies.</param>
public sealed partial class RequestBodySizeMiddleware(
    RouteLookup routes,
    RequestBodySizeOptions options,
    ILogger<RequestBodySizeMiddleware> logger) : IMiddleware
{
    /// <inheritdoc />
    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!routes.TryGetRoute(context, out RouteRule? route))
        {
            await next(context);
            return;
        }

        long limit = route.MaxRequestBodySize ?? options.MaxRequestBodySize;
        bool limited = limit != RequestBodySizeOptions.Unlimited;

        // Reject a declared-oversized body up front, before opening a backend connection or letting the
        // forwarder fail mid-copy (which logs a noisy stack trace). Chunked/undeclared bodies fall through
        // to the Kestrel limit set below, which rejects them during the read.
        if (limited && context.Request.ContentLength is { } declaredSize && declaredSize > limit)
        {
            LogDeclaredTooLarge(logger, route.HostPattern, declaredSize, limit, Source(route));
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return;
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } feature)
        {
            feature.MaxRequestBodySize = limited ? limit : null;
        }

        await next(context);

        // A 413 sent by the backend carries no forwarder error, so it is not reported as DockYarp's own refusal.
        if (context.Response.StatusCode == StatusCodes.Status413PayloadTooLarge
            && context.Features.Get<IForwarderErrorFeature>() is { Error: ForwarderError.RequestBodyClient })
        {
            LogTooLarge(logger, route.HostPattern, limit, Source(route));
        }
    }

    private static string Source(RouteRule route) =>
        route.MaxRequestBodySize is null ? RequestBodySizeOptions.ConfigurationKey : "DOCKYARP_MAX_BODY_SIZE";

    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Request body too large for {Host}: {DeclaredSize} bytes declared, limit {Limit} bytes ({LimitSource}).")]
    private static partial void LogDeclaredTooLarge(
        ILogger logger, string host, long declaredSize, long limit, string limitSource);

    [LoggerMessage(
        EventId = 2,
        Level = LogLevel.Warning,
        Message = "Request body too large for {Host}: limit {Limit} bytes ({LimitSource}).")]
    private static partial void LogTooLarge(ILogger logger, string host, long limit, string limitSource);
}
