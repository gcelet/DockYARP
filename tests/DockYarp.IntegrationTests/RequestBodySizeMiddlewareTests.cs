namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.App.ReverseProxy;
using DockYarp.Core.Configuration;
using DockYarp.Core.Models;
using DockYarp.Core.Stores;
using DockYarp.Security;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Tests for <see cref="RequestBodySizeMiddleware"/>.</summary>
public sealed class RequestBodySizeMiddlewareTests
{
    /// <summary>A matched route's limit is applied to the request body-size feature.</summary>
    [Test]
    public async Task AppliesRouteLimit()
    {
        RequestBodySizeMiddleware middleware = Middleware(
            new RouteRule { HostPattern = "app.local", ClusterId = "app", MaxRequestBodySize = 1000 });
        DefaultHttpContext context = Context();
        FakeBodySizeFeature feature = new();
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);

        await middleware.InvokeAsync(context, _ => Task.CompletedTask);

        feature.MaxRequestBodySize.Should().Be(1000);
    }

    /// <summary>The route's own limit wins over the global one, and zero lifts the limit.</summary>
    /// <param name="routeLimit">The limit of the route.</param>
    /// <param name="globalLimit">The proxy-wide limit.</param>
    /// <param name="expected">The limit set on the request.</param>
    [TestCase(null, 5000, 5000)]
    [TestCase(1000, 5000, 1000)]
    [TestCase(5000, 1000, 5000)]
    [TestCase(null, 0, null)]
    [TestCase(0, 1000, null)]
    [TestCase(1000, 0, 1000)]
    public async Task AppliesEffectiveLimit(int? routeLimit, int globalLimit, int? expected)
    {
        RequestBodySizeMiddleware middleware = Middleware(
            new RouteRule { HostPattern = "app.local", ClusterId = "app", MaxRequestBodySize = routeLimit },
            globalLimit);
        DefaultHttpContext context = Context();
        FakeBodySizeFeature feature = new() { MaxRequestBodySize = 42 };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);

        await middleware.InvokeAsync(context, _ => Task.CompletedTask);

        feature.MaxRequestBodySize.Should().Be(expected);
    }

    /// <summary>A request matching no route keeps the server's limit.</summary>
    [Test]
    public async Task NoRouteLeavesFeatureUnchanged()
    {
        RequestBodySizeMiddleware middleware = Middleware(new RouteRule { HostPattern = "other.local", ClusterId = "app" });
        DefaultHttpContext context = Context();
        context.Request.ContentLength = 50_000_000;
        FakeBodySizeFeature feature = new() { MaxRequestBodySize = 42 };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
        feature.MaxRequestBodySize.Should().Be(42);
    }

    /// <summary>A read-only feature (an upgraded connection) is left alone.</summary>
    [Test]
    public async Task ReadOnlyFeatureIsLeftAlone()
    {
        RequestBodySizeMiddleware middleware = Middleware(new RouteRule { HostPattern = "app.local", ClusterId = "app" });
        DefaultHttpContext context = Context();
        FakeBodySizeFeature feature = new() { IsReadOnly = true, MaxRequestBodySize = 42 };
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);

        await middleware.InvokeAsync(context, _ => Task.CompletedTask);

        feature.MaxRequestBodySize.Should().Be(42);
    }

    /// <summary>The global limit is read from the configuration, 30,000,000 bytes by default.</summary>
    /// <param name="value">The configured value.</param>
    /// <param name="expected">The resulting limit.</param>
    [TestCase(null, 30_000_000)]
    [TestCase("50000000", 50_000_000)]
    [TestCase("0", 0)]
    public void ReadsTheGlobalLimit(string? value, long expected) =>
        RequestBodySizeOptions.FromConfiguration(Configuration(value)).MaxRequestBodySize.Should().Be(expected);

    /// <summary>A negative global limit is refused with an error naming the key.</summary>
    [Test]
    public void NegativeGlobalLimitIsRefused()
    {
        Action read = () => RequestBodySizeOptions.FromConfiguration(Configuration("-1"));

        read.Should().Throw<InvalidOperationException>().WithMessage("Proxy:MaxRequestBodySize is -1*");
    }

    /// <summary>A request declaring a body larger than the route limit is rejected with 413 before proxying.</summary>
    [Test]
    public async Task DeclaredOversizedRejectedBeforeProxy()
    {
        RequestBodySizeMiddleware middleware = Middleware(
            new RouteRule { HostPattern = "app.local", ClusterId = "app", MaxRequestBodySize = 1000 });
        DefaultHttpContext context = Context();
        context.Request.ContentLength = 2000;
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        context.Response.StatusCode.Should().Be(StatusCodes.Status413PayloadTooLarge);
        nextCalled.Should().BeFalse();
    }

    /// <summary>A within-limit request is proxied, with the limit applied as the streaming backstop.</summary>
    [Test]
    public async Task WithinLimitIsProxied()
    {
        RequestBodySizeMiddleware middleware = Middleware(
            new RouteRule { HostPattern = "app.local", ClusterId = "app", MaxRequestBodySize = 1000 });
        DefaultHttpContext context = Context();
        context.Request.ContentLength = 500;
        FakeBodySizeFeature feature = new();
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);
        bool nextCalled = false;

        await middleware.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        nextCalled.Should().BeTrue();
        feature.MaxRequestBodySize.Should().Be(1000);
    }

    private static IConfiguration Configuration(string? value) => new ConfigurationBuilder()
        .AddInMemoryCollection([KeyValuePair.Create("Proxy:MaxRequestBodySize", value)])
        .Build();

    private static RequestBodySizeMiddleware Middleware(RouteRule route) =>
        Middleware(route, RequestBodySizeOptions.DefaultLimit);

    private static RequestBodySizeMiddleware Middleware(RouteRule route, long globalLimit)
    {
        RouteConfigStore store = new();
        store.Apply([route], []);
        return new RequestBodySizeMiddleware(
            new RouteLookup(store, new RoutingOptions()),
            new RequestBodySizeOptions(globalLimit),
            NullLogger<RequestBodySizeMiddleware>.Instance);
    }

    private static DefaultHttpContext Context()
    {
        DefaultHttpContext context = new();
        context.Request.Host = new HostString("app.local");
        context.Request.Path = "/";
        return context;
    }

    private sealed class FakeBodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly { get; init; }

        public long? MaxRequestBodySize { get; set; }
    }
}
