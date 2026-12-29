namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;
using DockYarp.Core.Stores;
using DockYarp.Docker.Labels;
using DockYarp.Docker.Mapping;
using DockYarp.Docker.Models;
using DockYarp.Tls;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Requests to a host whose cluster has no endpoint, as when all its containers are starting.</summary>
public sealed class NoDestinationIntegrationTests
{
    private const string EmptyHost = "starting.local";
    private const string OtherHost = "other.local";
    private const string ApiKey = "test-key";

    private static readonly Cluster EmptyCluster = new() { Id = "empty", Endpoints = [] };

    /// <summary>A known host without endpoint answers <c>503</c> with <c>Retry-After</c>.</summary>
    [Test]
    public async Task KnownHostAnswersServiceUnavailable()
    {
        using WebApplicationFactory<Program> factory = Factory();
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty" }]);

        using HttpResponseMessage response = await SendAsync(factory, EmptyHost);

        AssertNotReady(response);
    }

    /// <summary>A host nobody declares keeps the default response, without <c>Retry-After</c>.</summary>
    [Test]
    public async Task UnknownHostKeepsDefaultResponse()
    {
        using WebApplicationFactory<Program> factory = Factory();
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty" }]);

        using HttpResponseMessage response = await SendAsync(factory, "unknown.local");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Headers.RetryAfter.Should().BeNull();
    }

    /// <summary>The custom <c>503</c> page is served and the header is kept.</summary>
    [Test]
    public async Task CustomErrorPageKeepsRetryAfter()
    {
        DirectoryInfo pages = Directory.CreateTempSubdirectory("dockyarp-pages");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(pages.FullName, "503.html"), "<h1>back soon</h1>");
            using WebApplicationFactory<Program> factory = Factory(("ErrorPages:Directory", pages.FullName));
            Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty" }]);

            using HttpResponseMessage response = await SendAsync(factory, EmptyHost);

            AssertNotReady(response);
            (await response.Content.ReadAsStringAsync()).Should().Contain("back soon");
        }
        finally
        {
            pages.Delete(recursive: true);
        }
    }

    /// <summary>Basic Auth is checked before the host reveals that it is not ready.</summary>
    [Test]
    public async Task ProtectedHostStillAsksForCredentials()
    {
        using WebApplicationFactory<Program> factory = Factory();
        BasicAuthCredentials auth = new() { Username = "user", Password = "secret" };
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty", Auth = auth }]);

        using HttpResponseMessage response = await SendAsync(factory, EmptyHost);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>The redirect to HTTPS still comes first.</summary>
    [Test]
    public async Task HostIsStillRedirectedToHttps()
    {
        using WebApplicationFactory<Program> factory = Factory();
        HostTlsMetadata tls = new() { CertificateHost = EmptyHost, EnableHttpOnMissingCert = false };
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty", Tls = tls }]);

        using HttpResponseMessage response = await SendAsync(factory, EmptyHost);

        response.StatusCode.Should().Be(HttpStatusCode.PermanentRedirect);
        response.Headers.Location.Should().Be(new Uri($"https://{EmptyHost}/api/orders"));
    }

    /// <summary>The known host wins over a default host, a wildcard, and a shorter path of the same host.</summary>
    /// <param name="fallbackHost">The host pattern of the route that could serve the request instead.</param>
    /// <param name="emptyPath">The path of the route without endpoint.</param>
    [TestCase(OtherHost, null)]
    [TestCase("*.local", null)]
    [TestCase(EmptyHost, "/api")]
    public async Task KnownHostWinsOverFallback(string fallbackHost, string? emptyPath)
    {
        await using WebApplication backend = await StartBackendAsync();
        using WebApplicationFactory<Program> factory = Factory(("Routing:DefaultHost", OtherHost));
        Apply(
            factory,
            [
                new RouteRule { HostPattern = EmptyHost, PathPrefix = emptyPath, ClusterId = "empty" },
                new RouteRule { HostPattern = fallbackHost, ClusterId = "backend" },
            ],
            backend.Urls.First());

        using HttpResponseMessage response = await SendAsync(factory, EmptyHost);

        AssertNotReady(response);
    }

    /// <summary>When the default host itself has no endpoint, unknown hosts get the same answer.</summary>
    [Test]
    public async Task DefaultHostWithoutEndpointAnswersUnknownHosts()
    {
        using WebApplicationFactory<Program> factory = Factory(("Routing:DefaultHost", EmptyHost));
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty" }]);

        using HttpResponseMessage response = await SendAsync(factory, "unknown.local");

        AssertNotReady(response);
    }

    /// <summary>The host is served as soon as its cluster gets an endpoint, without a restart.</summary>
    [Test]
    public async Task HostIsServedOnceReady()
    {
        await using WebApplication backend = await StartBackendAsync();
        using WebApplicationFactory<Program> factory = Factory();
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "backend" }]);
        using HttpResponseMessage before = await SendAsync(factory, EmptyHost);

        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "backend" }], backend.Urls.First());
        using HttpResponseMessage after = await SendAsync(factory, EmptyHost);

        AssertNotReady(before);
        after.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>The dashboard says that no container is available, and the JSON API shows an empty list.</summary>
    [Test]
    public async Task AdminViewsShowTheEmptyCluster()
    {
        using WebApplicationFactory<Program> factory = Factory(
            ("AdminApi:ApiKey", ApiKey), ("AdminApi:Surface", "ApiAndDashboard"), ("AdminApi:Host", "localhost"));
        Apply(factory, [new RouteRule { HostPattern = EmptyHost, ClusterId = "empty" }]);
        using HttpClient client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", ApiKey);

        string dashboard = await client.GetStringAsync("/dashboard");
        string clusters = await client.GetStringAsync("/api/clusters");

        dashboard.Should().Contain(EmptyHost).And.Contain("no available container");
        clusters.Should().Contain("\"endpoints\":[]");
    }

    /// <summary>A certificate is requested for a container that is still starting.</summary>
    [Test]
    public void StartingContainerHostIsCertified()
    {
        ContainerInfo container = new()
        {
            Id = "c1",
            Name = "c1",
            Address = "10.0.0.1",
            Health = ContainerHealth.Starting,
            ExposedPorts = [],
            Labels = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DockerLabels.VirtualHost] = EmptyHost,
                [DockerLabels.VirtualPort] = "8080",
                [DockerLabels.LetsEncryptHost] = EmptyHost,
            },
        };
        ContainerMapResult result = ContainerMapper.Map([container]);

        RouteConfigSnapshot snapshot =
            new RouteConfigStore().Apply(result.Contribution.Routes, result.Contribution.Clusters);

        TlsDomains.Desired(snapshot).Should().ContainSingle(desired => desired.Host == EmptyHost);
    }

    private static void AssertNotReady(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter!.Delta.Should().Be(TimeSpan.FromSeconds(10));
    }

    private static WebApplicationFactory<Program> Factory(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            foreach ((string key, string value) in settings)
            {
                builder.UseSetting(key, value);
            }
        });

    private static void Apply(WebApplicationFactory<Program> factory, RouteRule[] routes, string address = "")
    {
        Cluster backend = new()
        {
            Id = "backend",
            Endpoints = address.Length == 0 ? [] : [new ClusterEndpoint("b1", address)],
        };
        factory.Services.GetRequiredService<IRouteConfigStore>().Apply([.. routes], [EmptyCluster, backend]);
    }

    private static async Task<HttpResponseMessage> SendAsync(WebApplicationFactory<Program> factory, string host)
    {
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        using HttpRequestMessage request = new(HttpMethod.Get, "/api/orders");
        request.Headers.Host = host;
        return await client.SendAsync(request);
    }

    private static async Task<WebApplication> StartBackendAsync()
    {
        WebApplication app = WebApplication.CreateBuilder().Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.MapFallback(() => Results.Text("ok"));
        await app.StartAsync();
        return app;
    }
}
