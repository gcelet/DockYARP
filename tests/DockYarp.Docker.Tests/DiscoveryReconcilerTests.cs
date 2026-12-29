namespace DockYarp.Docker.Tests;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.Core.Configuration;
using DockYarp.Core.Models;
using DockYarp.Core.Stores;
using DockYarp.Docker.Discovery;
using DockYarp.Docker.Labels;
using DockYarp.Docker.Models;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Tests for <see cref="DiscoveryReconciler"/>.</summary>
public sealed class DiscoveryReconcilerTests
{
    /// <summary>Reconciliation publishes the running containers into the store.</summary>
    [Test]
    public async Task ReconcilePublishesRunningContainers()
    {
        FakeContainerSource source = new();
        RouteConfigStore store = new();
        DiscoveryReconciler reconciler = new(source, store, new EmptyStaticConfigProvider(), new DockerDiscoveryOptions(), NullLogger<DiscoveryReconciler>.Instance);
        source.SetContainers(DiscoveryTestData.Container(
            "c1",
            "10.0.0.1",
            DiscoveryTestData.Labels((DockerLabels.VirtualHost, "app.local"), (DockerLabels.VirtualPort, "8080"))));

        await reconciler.ReconcileAsync(CancellationToken.None);

        store.Current.Routes.Should().ContainSingle(route => route.HostPattern == "app.local");
        store.Current.Clusters.Single().Endpoints.Should().ContainSingle();
    }

    /// <summary>Static configuration wins over discovery on a conflicting host.</summary>
    [Test]
    public async Task StaticConfigurationWinsOverDiscovery()
    {
        FakeContainerSource source = new();
        RouteConfigStore store = new();
        Cluster staticCluster = new()
        {
            Id = "app.local",
            Endpoints = [new ClusterEndpoint("static", "http://static:9999")],
        };
        RouteRule staticRoute = new() { HostPattern = "app.local", ClusterId = "app.local" };
        StaticProvider staticConfig = new(new ConfigContribution(ConfigSource.Static, [staticRoute], [staticCluster]));
        DiscoveryReconciler reconciler = new(source, store, staticConfig, new DockerDiscoveryOptions(), NullLogger<DiscoveryReconciler>.Instance);
        source.SetContainers(DiscoveryTestData.Container(
            "c1",
            "10.0.0.1",
            DiscoveryTestData.Labels((DockerLabels.VirtualHost, "app.local"), (DockerLabels.VirtualPort, "8080"))));

        await reconciler.ReconcileAsync(CancellationToken.None);

        store.Current.Clusters.Single(cluster => cluster.Id == "app.local")
            .Endpoints.Single().Address.Should().Be("http://static:9999");
    }

    /// <summary>When a container is gone at the next reconciliation, its route is removed.</summary>
    [Test]
    public async Task StoppedContainerIsRemovedOnReconcile()
    {
        FakeContainerSource source = new();
        RouteConfigStore store = new();
        DiscoveryReconciler reconciler = new(source, store, new EmptyStaticConfigProvider(), new DockerDiscoveryOptions(), NullLogger<DiscoveryReconciler>.Instance);
        source.SetContainers(DiscoveryTestData.Container(
            "c1",
            "10.0.0.1",
            DiscoveryTestData.Labels((DockerLabels.VirtualHost, "app.local"), (DockerLabels.VirtualPort, "8080"))));
        await reconciler.ReconcileAsync(CancellationToken.None);

        source.SetContainers();
        await reconciler.ReconcileAsync(CancellationToken.None);

        store.Current.Routes.Should().BeEmpty();
    }

    /// <summary>A host without endpoint gets one when its container becomes healthy.</summary>
    [Test]
    public async Task HostGetsItsEndpointWhenTheContainerBecomesHealthy()
    {
        FakeContainerSource source = new();
        RouteConfigStore store = new();
        DiscoveryReconciler reconciler = new(source, store, new EmptyStaticConfigProvider(), new DockerDiscoveryOptions(), NullLogger<DiscoveryReconciler>.Instance);
        ContainerInfo container = DiscoveryTestData.Container(
            "c1",
            "10.0.0.1",
            DiscoveryTestData.Labels((DockerLabels.VirtualHost, "app.local"), (DockerLabels.VirtualPort, "8080")));

        source.SetContainers(container with { Health = ContainerHealth.Starting });
        await reconciler.ReconcileAsync(CancellationToken.None);
        store.Current.Clusters.Single().Endpoints.Should().BeEmpty();

        source.SetContainers(container with { Health = ContainerHealth.Healthy });
        await reconciler.ReconcileAsync(CancellationToken.None);
        store.Current.Clusters.Single().Endpoints.Should().ContainSingle();
    }

    /// <summary>A network warning is logged once per container, and again only when it changes.</summary>
    [Test]
    public async Task NetworkWarningIsLoggedOnce()
    {
        FakeContainerSource source = new();
        RecordingLogger logger = new();
        DiscoveryReconciler reconciler = new(source, new RouteConfigStore(), new EmptyStaticConfigProvider(), new DockerDiscoveryOptions(), logger);
        ContainerInfo app = DiscoveryTestData.Container(
            "c1",
            "10.0.0.1",
            DiscoveryTestData.Labels((DockerLabels.VirtualHost, "app.local"), (DockerLabels.VirtualPort, "8080")))
            with { Name = "app", NetworkWarning = "first" };
        ContainerInfo database = DiscoveryTestData.Container("c2", "10.0.0.2", DiscoveryTestData.Labels())
            with { NetworkWarning = "database" };

        foreach (ContainerInfo container in (ContainerInfo[])[app, app, app with { NetworkWarning = "second" }, app with { Id = "c3", NetworkWarning = "second" }])
        {
            source.SetContainers(container, database);
            await reconciler.ReconcileAsync(CancellationToken.None);
        }

        logger.Lines.Where(static line => line.StartsWith("Container ", StringComparison.Ordinal)).Should().Equal(
            "Container app: first", "Container app: second", "Container app: second");
    }

    private sealed class RecordingLogger : ILogger<DiscoveryReconciler>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }

    private sealed class StaticProvider(ConfigContribution contribution) : IStaticConfigProvider
    {
        public ConfigContribution GetContribution() => contribution;
    }
}
