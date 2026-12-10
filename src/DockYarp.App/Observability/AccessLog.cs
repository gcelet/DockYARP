namespace DockYarp.App.Observability;

using Microsoft.Extensions.Logging;

/// <summary>High-performance, source-generated access-log message.</summary>
/// <remarks>The client address comes first, as in nginx's combined format; callers pass escaped request values.</remarks>
internal static partial class AccessLog
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Information,
        Message = "{RemoteIp} {Method} {Scheme}://{Host}{Path} responded {StatusCode} in {ElapsedMs} ms")]
    public static partial void Request(
        ILogger logger,
        string remoteIp,
        string method,
        string scheme,
        string host,
        string path,
        int statusCode,
        double elapsedMs);
}
