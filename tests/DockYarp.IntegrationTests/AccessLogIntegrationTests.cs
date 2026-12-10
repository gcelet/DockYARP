namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.App.Observability;
using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

/// <summary>Which requests reach the access log, through the real pipeline with an isolated admin host.</summary>
public sealed class AccessLogIntegrationTests
{
    private const string AdminHost = "admin.local";
    private const string AppHost = "app.local";

    /// <summary>A backend's <c>/api</c> traffic is logged, with the backend's status.</summary>
    [Test]
    public async Task ProxiedApiRequestIsLogged()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage response = await harness.SendAsync(AppHost, "/api/login");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await harness.WaitForEntryAsync($"://{AppHost}/api/login responded 401")).Should().BeTrue();
    }

    /// <summary>A backend's <c>/metrics</c> path on a non-admin host is logged.</summary>
    [Test]
    public async Task ProxiedMetricsPathIsLogged()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage response = await harness.SendAsync(AppHost, "/metrics");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await harness.WaitForEntryAsync($"://{AppHost}/metrics responded 200")).Should().BeTrue();
    }

    /// <summary>An admin API call without a key is logged, so rejected keys are visible.</summary>
    [Test]
    public async Task RejectedAdminApiCallIsLogged()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage response = await harness.SendAsync(AdminHost, "/api/routes");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await harness.WaitForEntryAsync($"://{AdminHost}/api/routes responded 401")).Should().BeTrue();
    }

    /// <summary>DockYarp's own scrape endpoint is not logged.</summary>
    [Test]
    public async Task ScrapeEndpointIsNotLogged()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage scrape = await harness.SendAsync(AdminHost, "/metrics");
        using HttpResponseMessage marker = await harness.SendAsync(AppHost, "/after-scrape");

        scrape.StatusCode.Should().Be(HttpStatusCode.OK);
        (await harness.WaitForEntryAsync($"://{AppHost}/after-scrape")).Should().BeTrue();
        harness.Entries.Should().NotContain(entry => entry.Contains($"://{AdminHost}/metrics", StringComparison.Ordinal));
    }

    private sealed class Harness : IDisposable
    {
        private readonly WebApplicationFactory<Program> factory;
        private readonly HttpClient client;
        private readonly RecordingProvider provider;

        private Harness(WebApplicationFactory<Program> factory, RecordingProvider provider)
        {
            this.factory = factory;
            this.provider = provider;
            client = factory.CreateClient();
        }

        public ConcurrentQueue<string> Entries => provider.Entries;

        public static async Task<Harness> StartAsync(Backend backend)
        {
            RecordingProvider recorder = new();
            WebApplicationFactory<Program> webFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("AdminApi:ApiKey", "test-key");
                builder.UseSetting("AdminApi:Surface", "Api");
                builder.UseSetting("AdminApi:Host", AdminHost);
                builder.ConfigureLogging(logging => logging.AddProvider(recorder));
            });
            Harness harness = new(webFactory, recorder);
            webFactory.Services.GetRequiredService<IRouteConfigStore>().Apply(
                [new RouteRule { HostPattern = AppHost, ClusterId = "app" }],
                [new Cluster { Id = "app", Endpoints = [new ClusterEndpoint("a", backend.Address)] }]);

            for (int attempt = 0; attempt < 100; attempt++)
            {
                using HttpResponseMessage response = await harness.SendAsync(AppHost, "/ready");
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return harness;
                }

                await Task.Delay(20);
            }

            throw new InvalidOperationException("Proxy configuration was not loaded in time.");
        }

        public async Task<HttpResponseMessage> SendAsync(string host, string path)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, path);
            request.Headers.Host = host;
            return await client.SendAsync(request);
        }

        // The entry is written once the pipeline returns, which can trail the client seeing the response.
        public async Task<bool> WaitForEntryAsync(string fragment)
        {
            for (int attempt = 0; attempt < 50; attempt++)
            {
                if (Entries.Any(entry => entry.Contains(fragment, StringComparison.Ordinal)))
                {
                    return true;
                }

                await Task.Delay(20);
            }

            return false;
        }

        public void Dispose()
        {
            client.Dispose();
            factory.Dispose();
        }
    }

    private sealed class RecordingProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) =>
            string.Equals(categoryName, typeof(AccessLogMiddleware).FullName, StringComparison.Ordinal)
                ? new RecordingLogger(Entries)
                : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => entries.Enqueue(formatter(state, exception));
    }

    private sealed class Backend : IAsyncDisposable
    {
        private readonly WebApplication app;

        private Backend(WebApplication app) => this.app = app;

        public string Address => app.Urls.First();

        // "/api/login" answers 401 like an API rejecting credentials; every other path answers 200.
        public static async Task<Backend> StartAsync()
        {
            WebApplication webApp = WebApplication.CreateBuilder().Build();
            webApp.Urls.Add("http://127.0.0.1:0");
            webApp.MapGet("/api/login", static () => Results.StatusCode(StatusCodes.Status401Unauthorized));
            webApp.MapFallback(static () => "ok");
            await webApp.StartAsync();
            return new Backend(webApp);
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
