namespace DockYarp.IntegrationTests;

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

using Yarp.ReverseProxy;
using Yarp.ReverseProxy.Model;

/// <summary>Connect-failure failover and passive exclusion through the real proxy pipeline.</summary>
public sealed class ConnectFailoverIntegrationTests
{
    private const string ReadyHost = "ready.local";
    private const string AppHost = "app.local";

    /// <summary>A cluster with a dead destination never surfaces a 502 to the client.</summary>
    [Test]
    public async Task DeadDestinationNeverSurfacesBadGateway()
    {
        await using Backend live = await Backend.StartAsync("live");
        using Harness harness = await Harness.StartAsync(live, ("a-dead", DeadAddress()), ("b-live", live.Address));

        for (int i = 0; i < 20; i++)
        {
            using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, AppHost);
            response.StatusCode.Should().Be(HttpStatusCode.OK, $"request {i} must be failed over");
        }
    }

    /// <summary>A POST failed over from a dead destination reaches the live one with its body and one forwarded hop.</summary>
    [Test]
    public async Task PostIsFailedOverWithIntactBody()
    {
        await using Backend live = await Backend.StartAsync("live");
        using Harness harness = await Harness.StartAsync(live, ("a-dead", DeadAddress()), ("b-live", live.Address));

        using HttpResponseMessage response = await harness.PostAsync(AppHost, "payload-123");
        string body = await response.Content.ReadAsStringAsync();

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string[] parts = body.Split('|');
        parts[0].Should().Be("live");
        parts[1].Should().NotContain(",", "the forwarded-for transform must add a single hop despite the retry");
        parts[2].Should().Be("payload-123");
    }

    /// <summary>After a connect failure the dead destination is excluded from the cluster's available destinations.</summary>
    [Test]
    public async Task DeadDestinationIsPassivelyExcluded()
    {
        await using Backend live = await Backend.StartAsync("live");
        using Harness harness = await Harness.StartAsync(live, ("a-dead", DeadAddress()), ("b-live", live.Address));

        using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, AppHost);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        IProxyStateLookup state = harness.Services.GetRequiredService<IProxyStateLookup>();
        string[] available = [];
        for (int attempt = 0; attempt < 50 && available.Length != 1; attempt++)
        {
            await Task.Delay(20);
            available = state.TryGetCluster("app", out ClusterState? cluster)
                ? [.. cluster.DestinationsState.AvailableDestinations.Select(static d => d.DestinationId)]
                : [];
        }

        available.Should().Equal("b-live");
    }

    /// <summary>When every destination refuses the connection the client gets 502.</summary>
    [Test]
    public async Task AllDeadDestinationsReturnBadGateway()
    {
        await using Backend ready = await Backend.StartAsync("ready");
        using Harness harness = await Harness.StartAsync(ready, ("a-dead", DeadAddress()), ("b-dead", DeadAddress()));

        using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, AppHost);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    /// <summary>A single dead destination returns 502.</summary>
    [Test]
    public async Task SingleDeadDestinationReturnsBadGateway()
    {
        await using Backend ready = await Backend.StartAsync("ready");
        using Harness harness = await Harness.StartAsync(ready, ("a-dead", DeadAddress()));

        using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, AppHost);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    /// <summary>A failure after the backend received the request is not replayed on another destination.</summary>
    [Test]
    public async Task FailureAfterSendIsNotRetried()
    {
        await using Backend live = await Backend.StartAsync("live");
        using Harness harness = await Harness.StartAsync(live, ("a-live", live.Address), ("b-live", live.Address));

        using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, AppHost, "/reset");

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        live.ResetHits.Should().Be(1);
    }

    /// <summary>A backend 5xx is returned as-is and does not exclude the destination.</summary>
    [Test]
    public async Task ServerErrorIsReturnedAndDoesNotExclude()
    {
        await using Backend first = await Backend.StartAsync("first");
        await using Backend second = await Backend.StartAsync("second");
        using Harness harness = await Harness.StartAsync(first, ("a-first", first.Address), ("b-second", second.Address));

        using HttpResponseMessage failed = await harness.SendAsync(HttpMethod.Get, AppHost, "/fail");
        await Task.Delay(200);
        using HttpResponseMessage next = await harness.SendAsync(HttpMethod.Get, AppHost);

        failed.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        (await next.Content.ReadAsStringAsync()).Should().StartWith("first|");
    }

    // A loopback port that was just released: connecting to it is refused.
    private static string DeadAddress()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return $"http://127.0.0.1:{port}";
    }

    private sealed class Harness : IDisposable
    {
        private readonly WebApplicationFactory<Program> factory;
        private readonly HttpClient client;

        private Harness(WebApplicationFactory<Program> factory)
        {
            this.factory = factory;
            client = factory.CreateClient();
        }

        public IServiceProvider Services => factory.Services;

        // FirstAlphabetical makes the dead "a-*" destination the first pick, so the first request exercises failover.
        // The ready host (single live destination) proves the configuration is loaded without touching the app cluster.
        public static async Task<Harness> StartAsync(Backend ready, params (string Id, string Address)[] endpoints)
        {
            Harness harness = new(new WebApplicationFactory<Program>());
            IRouteConfigStore store = harness.factory.Services.GetRequiredService<IRouteConfigStore>();
            store.Apply(
                [
                    new RouteRule { HostPattern = ReadyHost, ClusterId = "ready" },
                    new RouteRule { HostPattern = AppHost, ClusterId = "app" },
                ],
                [
                    new Cluster { Id = "ready", Endpoints = [new ClusterEndpoint("r", ready.Address)] },
                    new Cluster
                    {
                        Id = "app",
                        LoadBalancingPolicy = LoadBalancingPolicy.FirstAlphabetical,
                        Endpoints = [.. endpoints.Select(static e => new ClusterEndpoint(e.Id, e.Address))],
                    },
                ]);

            for (int attempt = 0; attempt < 100; attempt++)
            {
                using HttpResponseMessage response = await harness.SendAsync(HttpMethod.Get, ReadyHost);
                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return harness;
                }

                await Task.Delay(20);
            }

            throw new InvalidOperationException("Proxy configuration was not loaded in time.");
        }

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string host, string path = "/")
        {
            using HttpRequestMessage request = new(method, path);
            request.Headers.Host = host;
            return await client.SendAsync(request);
        }

        public async Task<HttpResponseMessage> PostAsync(string host, string content)
        {
            using HttpRequestMessage request = new(HttpMethod.Post, "/");
            request.Headers.Host = host;
            request.Content = new StringContent(content);
            return await client.SendAsync(request);
        }

        public void Dispose()
        {
            client.Dispose();
            factory.Dispose();
        }
    }

    private sealed class Backend : IAsyncDisposable
    {
        private readonly WebApplication app;
        private int resetHits;

        private Backend(WebApplication app) => this.app = app;

        public string Address => app.Urls.First();

        public int ResetHits => Volatile.Read(ref resetHits);

        // "/" echoes "<name>|<X-Forwarded-For>|<body>"; "/fail" answers 500; "/reset" aborts the connection mid-request.
        public static async Task<Backend> StartAsync(string name)
        {
            WebApplication webApp = WebApplication.CreateBuilder().Build();
            webApp.Urls.Add("http://127.0.0.1:0");
            Backend backend = new(webApp);
            webApp.MapGet("/fail", static () => Results.StatusCode(StatusCodes.Status500InternalServerError));
            webApp.MapGet("/reset", (HttpContext context) =>
            {
                Interlocked.Increment(ref backend.resetHits);
                context.Abort();
            });
            webApp.MapFallback(async (HttpContext context) =>
            {
                using StreamReader reader = new(context.Request.Body);
                string body = await reader.ReadToEndAsync(context.RequestAborted);
                return $"{name}|{context.Request.Headers["X-Forwarded-For"]}|{body}";
            });
            await webApp.StartAsync();
            return backend;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
