namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.App.Observability;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

/// <summary>Tests for <see cref="AccessLogMiddleware"/>.</summary>
public sealed class AccessLogMiddlewareTests
{
    /// <summary>When enabled, one access-log entry is emitted and the pipeline continues.</summary>
    [Test]
    public async Task LogsWhenEnabled()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions { Enabled = true }, logger);
        DefaultHttpContext context = Context();
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
        logger.Entries.Should().ContainSingle().Which.Should().Be(LogLevel.Information);
    }

    /// <summary>When disabled, no entry is emitted but the pipeline continues.</summary>
    [Test]
    public async Task DoesNotLogWhenDisabled()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions { Enabled = false }, logger);
        DefaultHttpContext context = Context();
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
        logger.Entries.Should().BeEmpty();
    }

    /// <summary>A request under an operator-configured prefix is not logged.</summary>
    [Test]
    public async Task DoesNotLogExcludedPath()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(
            new AccessLogOptions { Enabled = true, ExcludedPathPrefixes = ["/static"] },
            logger);
        DefaultHttpContext context = Context("/static/app.css");
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
        logger.Entries.Should().BeEmpty();
    }

    /// <summary>A request served by an endpoint marked with <see cref="AccessLogExclusion"/> is not logged.</summary>
    [Test]
    public async Task DoesNotLogMarkedEndpoint()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions(), logger);
        DefaultHttpContext context = Context("/metrics");

        await middleware.InvokeAsync(context, static ctx =>
        {
            ctx.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(AccessLogExclusion.Instance), "metrics"));
            return Task.CompletedTask;
        });

        logger.Entries.Should().BeEmpty();
    }

    /// <summary>With the default options, proxied <c>/api</c> and <c>/metrics</c> paths are logged.</summary>
    /// <param name="path">The request path.</param>
    [TestCase("/api/login")]
    [TestCase("/metrics")]
    public async Task LogsProxiedInfrastructureLookingPaths(string path)
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions(), logger);

        await middleware.InvokeAsync(Context(path), static _ => Task.CompletedTask);

        logger.Entries.Should().ContainSingle();
    }

    /// <summary>An unknown client address is written as <c>-</c>, so the address stays the first token.</summary>
    [Test]
    public async Task UnknownClientAddressIsWrittenAsDash()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions(), logger);

        await middleware.InvokeAsync(Context(), static _ => Task.CompletedTask);

        logger.Messages.Should().ContainSingle().Which.Should().StartWith("- GET http://app.local/orders responded ");
    }

    /// <summary>A custom-field entry renders its <c>key=value</c> line, not a collection type name.</summary>
    [Test]
    public async Task CustomFieldEntryRendersTheLine()
    {
        RecordingLogger logger = new();
        AccessLogMiddleware middleware = new(new AccessLogOptions { Fields = ["Method", "Path"] }, logger);

        await middleware.InvokeAsync(Context(), static _ => Task.CompletedTask);

        logger.Messages.Should().ContainSingle().Which.Should().Be("Method=GET Path=/orders");
    }

    private static DefaultHttpContext Context(string path = "/orders")
    {
        DefaultHttpContext context = new();
        context.Request.Method = "GET";
        context.Request.Scheme = "http";
        context.Request.Host = new HostString("app.local");
        context.Request.Path = path;
        return context;
    }

    private sealed class RecordingLogger : ILogger<AccessLogMiddleware>
    {
        public List<LogLevel> Entries { get; } = [];

        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(logLevel);
            Messages.Add(formatter(state, exception));
        }
    }
}
