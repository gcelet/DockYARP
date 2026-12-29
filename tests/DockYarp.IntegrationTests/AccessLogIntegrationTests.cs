namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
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
    private const string DownHost = "down.local";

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

    /// <summary>The default entry starts with the client address.</summary>
    [Test]
    public async Task DefaultEntryStartsWithClientAddress()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage response = await harness.SendAsync(AppHost, "/hello");

        (await harness.WaitForEntryAsync($"://{AppHost}/hello responded 200")).Should().BeTrue();
        string entry = harness.Entries.Single(e => e.Contains($"://{AppHost}/hello", StringComparison.Ordinal));
        entry.Should().StartWith("203.0.113.7 GET http://app.local/hello responded 200 in ");
    }

    /// <summary>The serving application fields name the cluster and the backend address.</summary>
    [Test]
    public async Task ServingApplicationFieldsAreLogged()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend, "Path", "ClusterId", "Destination");

        using HttpResponseMessage response = await harness.SendAsync(AppHost, "/hello");

        (await harness.WaitForEntryAsync($"Path=/hello ClusterId=app Destination={backend.Address}")).Should().BeTrue();
    }

    /// <summary>A line feed in the path is escaped, so the request yields a single log line.</summary>
    [Test]
    public async Task ControlCharactersInPathAreEscaped()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend);

        using HttpResponseMessage response = await harness.SendAsync(AppHost, "/a%0Ab%1Bc");

        (await harness.WaitForEntryAsync($"://{AppHost}/a\\x0Ab\\x1Bc responded")).Should().BeTrue();
        harness.Entries.Should().NotContain(entry => entry.Contains('\n', StringComparison.Ordinal)
            || entry.Contains('\u001B', StringComparison.Ordinal));
    }

    /// <summary>With the shipped log levels, no log of any category carries a credential of the query string.</summary>
    /// <param name="defaultLevel">The configured <c>Logging:LogLevel:Default</c>.</param>
    [TestCase("Information")]
    [TestCase("Debug")]
    public async Task QueryCredentialsAreInNoLog(string defaultLevel)
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartWithSettingsAsync(
            backend, [KeyValuePair.Create("Logging:LogLevel:Default", defaultLevel)]);

        using HttpResponseMessage proxied = await harness.SendAsync(AppHost, "/hello?apikey=s3cr3t");
        using HttpResponseMessage failed = await harness.SendAsync(DownHost, "/down?apikey=s3cr3t");
        using HttpResponseMessage unmatched = await harness.SendAsync("unknown.local", "/unknown?apikey=s3cr3t");

        proxied.StatusCode.Should().Be(HttpStatusCode.OK);
        failed.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        (await harness.WaitForEntryAsync("://unknown.local/unknown responded 404")).Should().BeTrue();
        harness.AllEntries.Should().Contain(entry => entry.Contains("HttpForwarder", StringComparison.Ordinal));
        harness.AllEntries.Should().NotContain(entry => entry.Contains("s3cr3t", StringComparison.Ordinal));
    }

    /// <summary>The selectable query and referrer fields are masked.</summary>
    [Test]
    public async Task QueryAndRefererFieldsAreMasked()
    {
        await using Backend backend = await Backend.StartAsync();
        using Harness harness = await Harness.StartAsync(backend, "Query", "Referer");

        using HttpResponseMessage response = await harness.SendAsync(
            AppHost, "/hello?page=2&ApiKey=s3cr3t", "https://app.local/a?access_token=s3cr3t&b=1");

        (await harness.WaitForEntryAsync(
            "Query=?page=2&ApiKey=*** Referer=https://app.local/a?access_token=***&b=1")).Should().BeTrue();
        harness.AllEntries.Should().NotContain(entry => entry.Contains("s3cr3t", StringComparison.Ordinal));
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

        // Every category, prefixed with its name, exceptions included.
        public ConcurrentQueue<string> AllEntries => provider.AllEntries;

        // Fields, when given, become AccessLog:Fields; none keeps the default entry.
        public static Task<Harness> StartAsync(Backend backend, params string[] fields)
        {
            IEnumerable<KeyValuePair<string, string>> settings = fields.Select(static (field, index) =>
                KeyValuePair.Create(string.Create(CultureInfo.InvariantCulture, $"AccessLog:Fields:{index}"), field));
            return StartWithSettingsAsync(backend, settings);
        }

        public static async Task<Harness> StartWithSettingsAsync(
            Backend backend, IEnumerable<KeyValuePair<string, string>> settings)
        {
            RecordingProvider recorder = new();
            WebApplicationFactory<Program> webFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseSetting("AdminApi:ApiKey", "test-key");
                builder.UseSetting("AdminApi:Surface", "Api");
                builder.UseSetting("AdminApi:Host", AdminHost);
                foreach ((string key, string value) in settings)
                {
                    builder.UseSetting(key, value);
                }

                builder.ConfigureLogging(logging => logging.AddProvider(recorder));
                builder.ConfigureServices(services => services.AddSingleton<IStartupFilter, ClientAddressFilter>());
            });
            Harness harness = new(webFactory, recorder);
            webFactory.Services.GetRequiredService<IRouteConfigStore>().Apply(
                [
                    new RouteRule { HostPattern = AppHost, ClusterId = "app" },
                    new RouteRule { HostPattern = DownHost, ClusterId = "down" },
                ],
                [
                    new Cluster { Id = "app", Endpoints = [new ClusterEndpoint("a", backend.Address)] },

                    // Nothing listens on port 1, so the connection is refused.
                    new Cluster { Id = "down", Endpoints = [new ClusterEndpoint("d", "http://127.0.0.1:1")] },
                ]);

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

        public Task<HttpResponseMessage> SendAsync(string host, string path) => SendAsync(host, path, referer: null);

        public async Task<HttpResponseMessage> SendAsync(string host, string path, string? referer)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, path);
            request.Headers.Host = host;
            if (referer is not null)
            {
                request.Headers.Referrer = new Uri(referer);
            }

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

    // TestServer has no peer address; give every request the IPv4-mapped form a dual-stack Kestrel reports.
    private sealed class ClientAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(static (context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.7");
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class RecordingProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ConcurrentQueue<string> AllEntries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this, categoryName);

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(RecordingProvider provider, string category) : ILogger
    {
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
            string message = formatter(state, exception);
            provider.AllEntries.Enqueue($"{category}: {message} {exception}");
            if (string.Equals(category, typeof(AccessLogMiddleware).FullName, StringComparison.Ordinal))
            {
                provider.Entries.Enqueue(message);
            }
        }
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
