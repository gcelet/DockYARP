namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.App.ReverseProxy;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;

using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Health;
using Yarp.ReverseProxy.Model;

/// <summary>Unit tests for the connect-failure classifier, passive health policy and failover middleware.</summary>
public sealed class ConnectFailoverTests
{
    private static readonly HttpRequestException Refused =
        new(HttpRequestError.ConnectionError, "Connection refused", new SocketException((int)SocketError.ConnectionRefused));

    /// <summary>Connection-establishment errors while sending the request are connect failures.</summary>
    /// <param name="requestError">The <see cref="HttpRequestError"/> carried by the exception.</param>
    [TestCase(HttpRequestError.ConnectionError)]
    [TestCase(HttpRequestError.NameResolutionError)]
    public void ClassifiesConnectFailures(HttpRequestError requestError)
    {
        ConnectFailure.IsConnectFailure(ContextWithError(ForwarderError.Request, new HttpRequestException(requestError, "x")))
            .Should().BeTrue();
    }

    /// <summary>TLS failures, failures after sending, and other forwarding stages are not connect failures.</summary>
    /// <param name="error">The forwarder error stage.</param>
    /// <param name="requestError">The <see cref="HttpRequestError"/> carried by the exception.</param>
    [TestCase(ForwarderError.Request, HttpRequestError.SecureConnectionError)]
    [TestCase(ForwarderError.Request, HttpRequestError.ResponseEnded)]
    [TestCase(ForwarderError.ResponseHeaders, HttpRequestError.ConnectionError)]
    [TestCase(ForwarderError.RequestTimedOut, HttpRequestError.ConnectionError)]
    public void DoesNotClassifyOtherFailures(ForwarderError error, HttpRequestError requestError)
    {
        ConnectFailure.IsConnectFailure(ContextWithError(error, new HttpRequestException(requestError, "x")))
            .Should().BeFalse();
    }

    /// <summary>A connect failure wrapped in another exception is still recognized.</summary>
    [Test]
    public void ClassifiesWrappedConnectFailure()
    {
        ConnectFailure.IsConnectException(new InvalidOperationException("outer", Refused)).Should().BeTrue();
    }

    /// <summary>A request without a forwarding error is not a connect failure.</summary>
    [Test]
    public void NoErrorIsNotConnectFailure()
    {
        ConnectFailure.IsConnectFailure(new DefaultHttpContext()).Should().BeFalse();
    }

    /// <summary>A connect failure marks the destination unhealthy for the default reactivation period.</summary>
    [Test]
    public void PolicyMarksDestinationUnhealthyOnConnectFailure()
    {
        RecordingHealthUpdater updater = new();
        ConnectFailurePassiveHealthPolicy policy = new(updater);
        DestinationState destination = new("d1");

        policy.RequestProxied(ContextWithError(ForwarderError.Request, Refused), NewCluster(), destination);

        updater.Calls.Should().ContainSingle()
            .Which.Should().Be((destination, DestinationHealth.Unhealthy, TimeSpan.FromSeconds(10)));
    }

    /// <summary>A cluster-configured reactivation period overrides the default.</summary>
    [Test]
    public void PolicyUsesClusterReactivationPeriod()
    {
        RecordingHealthUpdater updater = new();
        ConnectFailurePassiveHealthPolicy policy = new(updater);
        ClusterState cluster = NewCluster(new PassiveHealthCheckConfig { ReactivationPeriod = TimeSpan.FromSeconds(42) });

        policy.RequestProxied(ContextWithError(ForwarderError.Request, Refused), cluster, new DestinationState("d1"));

        updater.Calls.Should().ContainSingle().Which.Period.Should().Be(TimeSpan.FromSeconds(42));
    }

    /// <summary>Successful responses (including backend 5xx) and non-connect errors leave health untouched.</summary>
    [Test]
    public void PolicyIgnoresOtherOutcomes()
    {
        RecordingHealthUpdater updater = new();
        ConnectFailurePassiveHealthPolicy policy = new(updater);
        DefaultHttpContext serverError = new();
        serverError.Response.StatusCode = StatusCodes.Status500InternalServerError;

        policy.RequestProxied(serverError, NewCluster(), new DestinationState("d1"));
        policy.RequestProxied(ContextWithError(ForwarderError.ResponseBodyDestination, Refused), NewCluster(), new DestinationState("d1"));

        updater.Calls.Should().BeEmpty();
    }

    /// <summary>Remaining destinations exclude the tried ones and keep the original order.</summary>
    [Test]
    public void RemainingDestinationsExcludeTried()
    {
        DestinationState d1 = new("d1");
        DestinationState d2 = new("d2");
        DestinationState d3 = new("d3");

        ConnectFailoverMiddleware.RemainingDestinations([d1, d2, d3], [d2]).Should().Equal(d1, d3);
    }

    /// <summary>A connect failure is retried on the other destination, with the error state reset.</summary>
    [Test]
    public async Task RetriesOnAnotherDestinationAfterConnectFailure()
    {
        (DefaultHttpContext context, DestinationState dead, DestinationState live) = NewProxiedContext();
        List<DestinationState> attempted = [];

        await NewMiddleware().InvokeAsync(context, ctx => Forward(ctx, attempted, dead));

        attempted.Should().Equal(dead, live);
        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        context.Features.Get<IForwarderErrorFeature>().Should().BeNull();
    }

    /// <summary>When every destination refuses the connection, each is tried once and the 502 is kept.</summary>
    [Test]
    public async Task StopsAfterEachDestinationWasTriedOnce()
    {
        (DefaultHttpContext context, DestinationState first, DestinationState second) = NewProxiedContext();
        List<DestinationState> attempted = [];

        await NewMiddleware().InvokeAsync(context, ctx => Forward(ctx, attempted, first, second));

        attempted.Should().Equal(first, second);
        context.Response.StatusCode.Should().Be(StatusCodes.Status502BadGateway);
    }

    /// <summary>A request whose body was already read is not replayed.</summary>
    [Test]
    public async Task DoesNotRetryOnceBodyWasRead()
    {
        (DefaultHttpContext context, DestinationState dead, _) = NewProxiedContext();
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new CanHaveBody());
        context.Request.Body = new MemoryStream([1, 2, 3]);
        List<DestinationState> attempted = [];

        await NewMiddleware().InvokeAsync(
            context,
            async ctx =>
            {
                _ = await ctx.Request.Body.ReadAsync(new byte[1]);
                await Forward(ctx, attempted, dead);
            });

        attempted.Should().Equal(dead);
        context.Response.StatusCode.Should().Be(StatusCodes.Status502BadGateway);
    }

    /// <summary>A non-connect failure (backend received the request) is not retried.</summary>
    [Test]
    public async Task DoesNotRetryNonConnectFailure()
    {
        (DefaultHttpContext context, DestinationState first, _) = NewProxiedContext();
        int calls = 0;

        await NewMiddleware().InvokeAsync(
            context,
            ctx =>
            {
                calls++;
                ctx.Features.Get<IReverseProxyFeature>()!.ProxiedDestination = first;
                ctx.Response.StatusCode = StatusCodes.Status502BadGateway;
                ctx.Features.Set<IForwarderErrorFeature>(new FakeError(ForwarderError.ResponseHeaders, new HttpRequestException(HttpRequestError.ResponseEnded, "reset")));
                return Task.CompletedTask;
            });

        calls.Should().Be(1);
    }

    /// <summary>A request outside the proxy pipeline (no proxy feature) is passed through untouched.</summary>
    [Test]
    public async Task PassesThroughWithoutProxyFeature()
    {
        int calls = 0;

        await NewMiddleware().InvokeAsync(
            new DefaultHttpContext(),
            _ =>
            {
                calls++;
                return Task.CompletedTask;
            });

        calls.Should().Be(1);
    }

    private static ConnectFailoverMiddleware NewMiddleware() => new(NullLogger<ConnectFailoverMiddleware>.Instance);

    // Simulates load balancing (first available destination) + forwarding: destinations in `dead` refuse connections.
    private static Task Forward(HttpContext context, List<DestinationState> attempted, params DestinationState[] dead)
    {
        IReverseProxyFeature proxy = context.Features.Get<IReverseProxyFeature>()!;
        DestinationState chosen = proxy.AvailableDestinations[0];
        proxy.ProxiedDestination = chosen;
        attempted.Add(chosen);
        if (Array.IndexOf(dead, chosen) >= 0)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            context.Features.Set<IForwarderErrorFeature>(new FakeError(ForwarderError.Request, Refused));
        }

        return Task.CompletedTask;
    }

    private static ProxiedContext NewProxiedContext()
    {
        DestinationState first = new("d1");
        DestinationState second = new("d2");
        ClusterState cluster = NewCluster();
        cluster.DestinationsState = new ClusterDestinationsState([first, second], [first, second]);
        RouteModel route = new(new RouteConfig { RouteId = "r", ClusterId = "app" }, cluster, HttpTransformer.Empty);

        DefaultHttpContext context = new();
        context.Features.Set<IReverseProxyFeature>(new FakeProxyFeature(route, cluster.Model, [first, second]));
        return new ProxiedContext(context, first, second);
    }

    private static ClusterState NewCluster(PassiveHealthCheckConfig? passive = null)
    {
        ClusterConfig config = new()
        {
            ClusterId = "app",
            HealthCheck = passive is null ? null : new HealthCheckConfig { Passive = passive },
        };
        return new ClusterState("app", new ClusterModel(config, new HttpMessageInvoker(new SocketsHttpHandler())));
    }

    private static DefaultHttpContext ContextWithError(ForwarderError error, Exception exception)
    {
        DefaultHttpContext context = new();
        context.Features.Set<IForwarderErrorFeature>(new FakeError(error, exception));
        return context;
    }

    private sealed record ProxiedContext(DefaultHttpContext Context, DestinationState First, DestinationState Second);

    private sealed record FakeError(ForwarderError Error, Exception? Exception) : IForwarderErrorFeature;

    private sealed class CanHaveBody : IHttpRequestBodyDetectionFeature
    {
        bool IHttpRequestBodyDetectionFeature.CanHaveBody => true;
    }

    private sealed class FakeProxyFeature(RouteModel route, ClusterModel cluster, IReadOnlyList<DestinationState> all)
        : IReverseProxyFeature
    {
        public RouteModel Route { get; } = route;

        public ClusterModel Cluster { get; set; } = cluster;

        public IReadOnlyList<DestinationState> AllDestinations { get; } = all;

        public IReadOnlyList<DestinationState> AvailableDestinations { get; set; } = all;

        public DestinationState? ProxiedDestination { get; set; }
    }

    private sealed class RecordingHealthUpdater : IDestinationHealthUpdater
    {
        public List<(DestinationState Destination, DestinationHealth Health, TimeSpan Period)> Calls { get; } = [];

        public void SetActive(ClusterState cluster, IEnumerable<NewActiveDestinationHealth> newHealthStates)
        {
        }

        public void SetPassive(ClusterState cluster, DestinationState destination, DestinationHealth newHealth, TimeSpan reactivationPeriod) =>
            Calls.Add((destination, newHealth, reactivationPeriod));
    }
}
