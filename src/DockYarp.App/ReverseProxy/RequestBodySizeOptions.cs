namespace DockYarp.App.ReverseProxy;

using System;
using System.Globalization;

using Microsoft.Extensions.Configuration;

/// <summary>The proxy-wide request body-size limit.</summary>
/// <param name="MaxRequestBodySize">
/// The limit in bytes for a route that defines none; <see cref="Unlimited"/> removes it.
/// </param>
public sealed record RequestBodySizeOptions(long MaxRequestBodySize = RequestBodySizeOptions.DefaultLimit)
{
    /// <summary>The configuration key of the global limit.</summary>
    public const string ConfigurationKey = "Proxy:MaxRequestBodySize";

    /// <summary>The value that means "no limit", as in nginx's <c>client_max_body_size</c>.</summary>
    public const long Unlimited = 0;

    /// <summary>The limit applied when nothing is configured, equal to Kestrel's own default.</summary>
    public const long DefaultLimit = 30_000_000;

    /// <summary>Reads the options from <see cref="ConfigurationKey"/>.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured options.</returns>
    /// <exception cref="InvalidOperationException">The configured limit is negative or not a number.</exception>
    public static RequestBodySizeOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        long limit = configuration.GetValue(ConfigurationKey, DefaultLimit);
        return limit >= 0
            ? new RequestBodySizeOptions(limit)
            : throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"{ConfigurationKey} is {limit}. Set a number of bytes, or {Unlimited} for no limit."));
    }
}
