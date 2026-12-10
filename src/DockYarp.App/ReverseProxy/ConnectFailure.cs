namespace DockYarp.App.ReverseProxy;

using System;
using System.Net.Http;

using Microsoft.AspNetCore.Http;

using Yarp.ReverseProxy.Forwarder;

/// <summary>Classifies a forwarding failure as a failure to establish the connection to the destination.</summary>
/// <remarks>
/// Shared by <see cref="ConnectFailoverMiddleware"/> and <see cref="ConnectFailurePassiveHealthPolicy"/> so that
/// retrying a request and excluding a destination always follow the same rule. Only connection-establishment
/// errors qualify: the backend never saw the request, so replaying it elsewhere is safe. TLS handshake failures
/// (<see cref="HttpRequestError.SecureConnectionError"/>) are deliberately excluded — they are a configuration
/// error that would hit every request, and failing over would only hide it.
/// </remarks>
public static class ConnectFailure
{
    /// <summary>Returns whether the current request's forwarding error is a connection-establishment failure.</summary>
    /// <param name="context">The proxied request's context.</param>
    /// <returns><see langword="true"/> when the destination could not be connected to.</returns>
    public static bool IsConnectFailure(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        IForwarderErrorFeature? error = context.Features.Get<IForwarderErrorFeature>();
        return error is { Error: ForwarderError.Request } && IsConnectException(error.Exception);
    }

    /// <summary>Returns whether an exception chain contains a connection-establishment failure.</summary>
    /// <param name="exception">The forwarding exception, possibly wrapped.</param>
    /// <returns><see langword="true"/> for a refused/unreachable connection or an unresolvable host name.</returns>
    public static bool IsConnectException(Exception? exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError })
            {
                return true;
            }
        }

        return false;
    }
}
