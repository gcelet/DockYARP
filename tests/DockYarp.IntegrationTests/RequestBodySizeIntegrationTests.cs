namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.App.ReverseProxy;
using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>Request body-size limits through a real Kestrel listener.</summary>
/// <remarks><c>TestServer</c> enforces no body limit, so it cannot show how an oversized body ends.</remarks>
public sealed class RequestBodySizeIntegrationTests
{
    private const string GlobalHost = "global.local";
    private const string OwnLimitHost = "own.local";
    private const string BackendRefusal = "/refuse";

    /// <summary>A declared oversized body is refused without contacting the backend, with one readable log line.</summary>
    [Test]
    public async Task DeclaredOversizedBodyIsRefusedWithoutTheBackend()
    {
        await using Backend backend = await Backend.StartAsync();
        await using Harness harness = await Harness.StartAsync(backend, 1000);

        using HttpResponseMessage response = await harness.PostAsync(GlobalHost, "/", 5000, chunked: false);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        backend.Requests.Should().Be(0);
        harness.Warnings.Should().Equal(
            "Request body too large for global.local: 5000 bytes declared, limit 1000 bytes (Proxy:MaxRequestBodySize).");
    }

    /// <summary>A chunked oversized body is refused while it is read, and the reason is logged.</summary>
    [Test]
    public async Task ChunkedOversizedBodyIsRefused()
    {
        await using Backend backend = await Backend.StartAsync();
        await using Harness harness = await Harness.StartAsync(backend, 1000);

        using HttpResponseMessage response = await harness.PostAsync(GlobalHost, "/", 5000, chunked: true);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        (await harness.WaitForWarningAsync(
            "Request body too large for global.local: limit 1000 bytes (Proxy:MaxRequestBodySize).")).Should().BeTrue();
    }

    /// <summary>The route's own limit wins over the global one, and the log names it.</summary>
    [Test]
    public async Task RouteLimitWins()
    {
        await using Backend backend = await Backend.StartAsync();
        await using Harness harness = await Harness.StartAsync(backend, 1000);

        using HttpResponseMessage accepted = await harness.PostAsync(OwnLimitHost, "/", 2000, chunked: false);
        using HttpResponseMessage refused = await harness.PostAsync(OwnLimitHost, "/", 5000, chunked: false);

        (await accepted.Content.ReadAsStringAsync()).Should().Be("2000");
        refused.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        harness.Warnings.Should().Equal(
            "Request body too large for own.local: 5000 bytes declared, limit 3000 bytes (DOCKYARP_MAX_BODY_SIZE).");
    }

    /// <summary>With no limit, a body above Kestrel's default reaches the backend whole.</summary>
    [Test]
    public async Task UnlimitedBodyReachesTheBackend()
    {
        await using Backend backend = await Backend.StartAsync();
        await using Harness harness = await Harness.StartAsync(backend, 0);

        using HttpResponseMessage declared = await harness.PostAsync(GlobalHost, "/", 31_000_000, chunked: false);
        using HttpResponseMessage undeclared = await harness.PostAsync(GlobalHost, "/", 31_000_000, chunked: true);

        (await declared.Content.ReadAsStringAsync()).Should().Be("31000000");
        (await undeclared.Content.ReadAsStringAsync()).Should().Be("31000000");
        harness.Warnings.Should().BeEmpty();
    }

    /// <summary>A <c>413</c> sent by the backend is passed through and not reported as DockYarp's own.</summary>
    [Test]
    public async Task BackendRefusalIsNotReported()
    {
        await using Backend backend = await Backend.StartAsync();
        await using Harness harness = await Harness.StartAsync(backend, 1000);

        using HttpResponseMessage response = await harness.PostAsync(GlobalHost, BackendRefusal, 10, chunked: false);
        using HttpResponseMessage marker = await harness.PostAsync(OwnLimitHost, "/", 5000, chunked: false);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
        harness.Warnings.Should().ContainSingle().Which.Should().Contain("own.local");
    }

    private sealed class Harness : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> factory;
        private readonly RecordingProvider provider;
        private readonly HttpClient client;

        private Harness(WebApplicationFactory<Program> factory, RecordingProvider provider, Uri address)
        {
            this.factory = factory;
            this.provider = provider;
            client = new HttpClient { BaseAddress = address };
        }

        // Warnings of the proxy: DockYarp's body-size lines, and the forwarder's (with their stack traces).
        public IEnumerable<string> Warnings => provider.Warnings;

        public static async Task<Harness> StartAsync(Backend backend, long globalLimit)
        {
            RecordingProvider recorder = new();
            WebApplicationFactory<Program> webFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Server:HttpPort", "0");
                builder.UseSetting("Server:HttpsPort", "0");
                builder.UseSetting("Proxy:MaxRequestBodySize", globalLimit.ToString(CultureInfo.InvariantCulture));
                builder.ConfigureLogging(logging => logging.AddProvider(recorder));
            });
            webFactory.UseKestrel();
            webFactory.StartServer();

            // DockYarp binds the HTTP endpoint first.
            string bound = webFactory.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!.Addresses.First();
            Harness harness = new(webFactory, recorder, new UriBuilder("http", "127.0.0.1", new Uri(bound).Port).Uri);
            webFactory.Services.GetRequiredService<IRouteConfigStore>().Apply(
                [
                    new RouteRule { HostPattern = GlobalHost, ClusterId = "app" },
                    new RouteRule { HostPattern = OwnLimitHost, ClusterId = "app", MaxRequestBodySize = 3000 },
                ],
                [new Cluster { Id = "app", Endpoints = [new ClusterEndpoint("a", backend.Address)] }]);
            await harness.WaitUntilRoutedAsync();
            backend.ResetRequests();
            return harness;
        }

        public async Task<HttpResponseMessage> PostAsync(string host, string path, int size, bool chunked)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = new ByteArrayContent(new byte[size]) };
            request.Headers.Host = host;
            request.Headers.TransferEncodingChunked = chunked;
            return await client.SendAsync(request);
        }

        // For a body refused while it is read, the line is written after the client may have seen the response.
        public async Task<bool> WaitForWarningAsync(string expected)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                if (Warnings.Contains(expected, StringComparer.Ordinal))
                {
                    return true;
                }

                await Task.Delay(20);
            }

            return false;
        }

        public ValueTask DisposeAsync()
        {
            client.Dispose();
            return factory.DisposeAsync();
        }

        private async Task WaitUntilRoutedAsync()
        {
            for (int attempt = 0; attempt < 100; attempt++)
            {
                using HttpResponseMessage response = await PostAsync(GlobalHost, "/", 0, chunked: false);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return;
                }

                await Task.Delay(20);
            }

            throw new InvalidOperationException("Proxy configuration was not loaded in time.");
        }
    }

    private sealed class RecordingProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> warnings = new();

        public IEnumerable<string> Warnings => warnings;

        public ILogger CreateLogger(string categoryName) =>
            string.Equals(categoryName, typeof(RequestBodySizeMiddleware).FullName, StringComparison.Ordinal)
            || categoryName.StartsWith("Yarp.", StringComparison.Ordinal)
                ? new RecordingLogger(warnings)
                : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(ConcurrentQueue<string> warnings) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                warnings.Enqueue(formatter(state, exception));
            }
        }
    }

    // Answers with the number of body bytes received, or 413 on the refusal path.
    private sealed class Backend : IAsyncDisposable
    {
        private readonly WebApplication app;
        private int requests;

        private Backend(WebApplication app) => this.app = app;

        public string Address => app.Urls.First();

        public int Requests => Volatile.Read(ref requests);

        public static async Task<Backend> StartAsync()
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder();
            builder.WebHost.ConfigureKestrel(static kestrel => kestrel.Limits.MaxRequestBodySize = null);
            WebApplication webApp = builder.Build();
            Backend backend = new(webApp);
            webApp.Urls.Add("http://127.0.0.1:0");
            webApp.Run(backend.HandleAsync);
            await webApp.StartAsync();
            return backend;
        }

        public void ResetRequests() => Volatile.Write(ref requests, 0);

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }

        private async Task HandleAsync(HttpContext context)
        {
            Interlocked.Increment(ref requests);
            using CountingStream counter = new();
            await context.Request.Body.CopyToAsync(counter, context.RequestAborted);
            if (context.Request.Path == BackendRefusal)
            {
                context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                return;
            }

            await context.Response.WriteAsync(counter.Count.ToString(CultureInfo.InvariantCulture), context.RequestAborted);
        }
    }

    private sealed class CountingStream : Stream
    {
        public long Count { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => Count;

        public override long Position
        {
            get => Count;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            // Nothing is buffered.
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Count += count;
    }
}
