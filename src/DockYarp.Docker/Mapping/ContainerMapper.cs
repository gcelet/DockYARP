namespace DockYarp.Docker.Mapping;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using DockYarp.Core.Configuration;
using DockYarp.Core.Models;
using DockYarp.Docker.Discovery;
using DockYarp.Docker.Labels;
using DockYarp.Docker.Models;

/// <summary>Maps discovered containers into a dynamic <see cref="ConfigContribution"/>.</summary>
/// <remarks>
/// Containers sharing a <c>VIRTUAL_HOST</c> are aggregated into a single cluster (one endpoint per
/// container, keyed by container id). A container with <c>VIRTUAL_HOST_MULTIPORTS</c> instead contributes one
/// route/cluster per host/path entry. Invalid containers are skipped and reported as warnings. A container
/// excluded for its health still declares its hosts, so a host nobody can serve yet differs from an unknown one.
/// </remarks>
public static class ContainerMapper
{
    /// <summary>Maps the given containers with the default discovery options.</summary>
    /// <param name="containers">The discovered containers.</param>
    /// <returns>The dynamic contribution plus warnings for skipped containers.</returns>
    public static ContainerMapResult Map(IReadOnlyList<ContainerInfo> containers) =>
        Map(containers, new DockerDiscoveryOptions());

    /// <summary>Maps the given containers.</summary>
    /// <param name="containers">The discovered containers.</param>
    /// <param name="options">Discovery options deciding whether starting containers may be routed.</param>
    /// <returns>The dynamic contribution plus warnings for skipped containers.</returns>
    public static ContainerMapResult Map(IReadOnlyList<ContainerInfo> containers, DockerDiscoveryOptions options)
    {
        ArgumentNullException.ThrowIfNull(containers);
        ArgumentNullException.ThrowIfNull(options);

        ImmutableArray<string>.Builder warnings = ImmutableArray.CreateBuilder<string>();
        Dictionary<string, HostGroup> hostGroups = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, MultiportGroup> multiportGroups = new(StringComparer.OrdinalIgnoreCase);

        // A host takes its settings from its first container, so the ones that can serve it go first (stable sort).
        foreach (ContainerInfo container in containers.OrderBy(static container => HealthRank(container.Health)))
        {
            bool excluded = container.Health is ContainerHealth.Unhealthy
                || (container.Health is ContainerHealth.Starting && !options.RouteStartingContainers);

            // No reachable address (e.g. host mode without a host address, or the proxy shares none of the
            // container's networks): skip rather than build a broken scheme://:port endpoint.
            if (!excluded && string.IsNullOrEmpty(container.Address))
            {
                string reason = container.IsHostNetwork
                    ? "host-network container requires Docker:HostAddress"
                    : "no reachable network address";
                warnings.Add($"{container.Name} ({Short(container.Id)}): {reason}; not routed.");
                continue;
            }

            // Effective config = labels overlaid by environment variables (env wins); read all knobs from it.
            IReadOnlyDictionary<string, string> config = LabelParser.EffectiveConfig(container);
            bool declared = config.ContainsKey(DockerLabels.VirtualHostMultiports)
                ? ProcessMultiports(container, config, multiportGroups, warnings)
                : ProcessClassic(container, config, hostGroups, warnings);
            if (excluded && declared)
            {
                warnings.Add($"{container.Name} ({Short(container.Id)}): excluded while {container.Health} (not routed).");
            }
        }

        List<(RouteRule Route, Cluster Cluster)> mapped =
        [
            .. hostGroups.Select(group => (group.Value.BuildRoute(group.Key), group.Value.BuildCluster(group.Key, options))),
            .. multiportGroups.Select(group => (group.Value.BuildRoute(group.Key), group.Value.BuildCluster(group.Key, options))),
        ];

        // A host can be declared both ways; the declaration without endpoint must not hide the one that serves it.
        HashSet<string> served = new(
            mapped.Where(static pair => !pair.Cluster.Endpoints.IsEmpty).Select(static pair => pair.Cluster.Id),
            StringComparer.OrdinalIgnoreCase);
        mapped.RemoveAll(pair => pair.Cluster.Endpoints.IsEmpty && served.Contains(pair.Cluster.Id));

        ConfigContribution contribution = new(
            ConfigSource.Dynamic, [.. mapped.Select(static pair => pair.Route)], [.. mapped.Select(static pair => pair.Cluster)]);
        return new ContainerMapResult(contribution, warnings.ToImmutable());
    }

    private static int HealthRank(ContainerHealth health) =>
        health switch
        {
            ContainerHealth.Starting => 1,
            ContainerHealth.Unhealthy => 2,
            _ => 0,
        };

    private static bool ProcessClassic(
        ContainerInfo container,
        IReadOnlyDictionary<string, string> effectiveConfig,
        Dictionary<string, HostGroup> groups,
        ImmutableArray<string>.Builder warnings)
    {
        if (!LabelParser.TryParse(container, out ContainerLabelConfig? config, out string? error))
        {
            warnings.Add($"{container.Name} ({Short(container.Id)}): {error}");
            return false;
        }

        AddCommonWarnings(container, effectiveConfig, warnings);
        if (LabelParser.HasUnsupportedProto(effectiveConfig))
        {
            warnings.Add($"{container.Name} ({Short(container.Id)}): unsupported {DockerLabels.VirtualProto}; defaulting to http.");
        }

        // A comma-separated VIRTUAL_HOST fans the container out to one route/cluster per host.
        foreach (string host in config.Hosts)
        {
            if (!groups.TryGetValue(host, out HostGroup? group))
            {
                group = new HostGroup(config);
                groups.Add(host, group);
            }

            group.Add(container, config);
        }

        return true;
    }

    private static bool ProcessMultiports(
        ContainerInfo container,
        IReadOnlyDictionary<string, string> effectiveConfig,
        Dictionary<string, MultiportGroup> groups,
        ImmutableArray<string>.Builder warnings)
    {
        string yaml = effectiveConfig[DockerLabels.VirtualHostMultiports];
        if (!MultiportParser.TryParse(yaml, out ImmutableArray<MultiportEntry> entries, out string? error))
        {
            warnings.Add($"{container.Name} ({Short(container.Id)}): invalid {DockerLabels.VirtualHostMultiports}: {error}");
            return false;
        }

        if (entries.IsEmpty)
        {
            warnings.Add($"{container.Name} ({Short(container.Id)}): {DockerLabels.VirtualHostMultiports} has no valid entries.");
            return false;
        }

        AddCommonWarnings(container, effectiveConfig, warnings);
        ContainerLabelConfig common = LabelParser.ParseCommon(effectiveConfig);
        foreach (MultiportEntry entry in entries)
        {
            string clusterId = ClusterId(entry.Host, entry.Path);
            if (!groups.TryGetValue(clusterId, out MultiportGroup? group))
            {
                group = new MultiportGroup(entry.Host, entry.Path, entry.Dest, common);
                groups.Add(clusterId, group);
            }

            group.Add(container, entry);
        }

        return true;
    }

    private static void AddCommonWarnings(
        ContainerInfo container, IReadOnlyDictionary<string, string> config, ImmutableArray<string>.Builder warnings)
    {
        string id = Short(container.Id);
        if (LabelParser.HasIncompleteAuth(config))
        {
            warnings.Add($"{container.Name} ({id}): incomplete auth labels; route left unprotected.");
        }

        if (LabelParser.HasInvalidPriority(config))
        {
            warnings.Add($"{container.Name} ({id}): invalid {DockerLabels.Priority}; using priority 0.");
        }

        if (LabelParser.HasUnsupportedHttpsMethod(config))
        {
            warnings.Add($"{container.Name} ({id}): unrecognized {DockerLabels.HttpsMethod}; using redirect.");
        }

        if (LabelParser.HasUnsupportedLoadBalancing(config))
        {
            warnings.Add($"{container.Name} ({id}): unrecognized {DockerLabels.LoadBalancing}; using round-robin.");
        }

        if (LabelParser.HasUnsupportedAffinity(config))
        {
            warnings.Add($"{container.Name} ({id}): unrecognized {DockerLabels.SessionAffinity}; affinity not applied.");
        }

        if (LabelParser.HasUnsupportedClientCert(config))
        {
            warnings.Add($"{container.Name} ({id}): unrecognized {DockerLabels.ClientCert}; requiring no client certificate.");
        }

        if (LabelParser.HasUnsupportedAcmeChallenge(config))
        {
            warnings.Add($"{container.Name} ({id}): unrecognized {DockerLabels.AcmeChallenge}; using http-01.");
        }

        if (LabelParser.HasInvalidProxyTimeout(config))
        {
            warnings.Add($"{container.Name} ({id}): invalid {DockerLabels.ProxyTimeout}; no timeout applied.");
        }

        if (LabelParser.HasInvalidMaxBodySize(config))
        {
            warnings.Add($"{container.Name} ({id}): invalid {DockerLabels.MaxBodySize}; the global body-size limit applies.");
        }

        if (LabelParser.HasInvalidExternalHttpsPort(config))
        {
            warnings.Add($"{container.Name} ({id}): invalid {DockerLabels.ExternalHttpsPort}; the default HTTPS port is used.");
        }

        if (LabelParser.HasInvalidMaxConnections(config))
        {
            warnings.Add($"{container.Name} ({id}): invalid {DockerLabels.MaxConnections}; default connection pooling is used.");
        }
    }

    private static string ClusterId(string host, string path) =>
        RoutePath(path) is { } routePath ? string.Concat(host, routePath) : host;

    private static string? RoutePath(string path) =>
        string.IsNullOrEmpty(path) || path == "/" ? null : path;

    private static string Short(string id) => id.Length <= 12 ? id : id[..12];

    /// <summary>The endpoints of one cluster, keeping starting containers apart as a last resort.</summary>
    private sealed class EndpointSet
    {
        private readonly List<ClusterEndpoint> routable = [];
        private readonly List<ClusterEndpoint> starting = [];

        public void Add(ContainerInfo container, BackendScheme scheme, int port)
        {
            if (container.Health is ContainerHealth.Unhealthy || string.IsNullOrEmpty(container.Address))
            {
                return;
            }

            List<ClusterEndpoint> target = container.Health is ContainerHealth.Starting ? starting : routable;
            target.Add(ClusterEndpoint.Create(container.Id, scheme, container.Address, port));
        }

        public ImmutableArray<ClusterEndpoint> Select(DockerDiscoveryOptions options) =>
            routable.Count == 0 && options.RouteStartingContainers ? [.. starting] : [.. routable];
    }

    private sealed class HostGroup(ContainerLabelConfig first)
    {
        private readonly EndpointSet endpoints = new();

        public void Add(ContainerInfo container, ContainerLabelConfig config) =>
            endpoints.Add(container, config.Scheme, config.Port);

        public RouteRule BuildRoute(string host)
        {
            // A host with LETSENCRYPT_HOST or a CERT_NAME shared certificate is served over HTTPS; a CERT_NAME-only
            // host certifies the vhost itself (no ACME).
            string? letsEncryptHost = first.LetsEncryptHost is { Length: > 0 } ? first.LetsEncryptHost : null;
            HostTlsMetadata? tls = letsEncryptHost is not null || first.CertName is { Length: > 0 }
                ? new HostTlsMetadata
                {
                    CertificateHost = letsEncryptHost ?? host,
                    ContactEmail = first.LetsEncryptEmail,
                    ChallengeType = first.ChallengeType,
                    Method = first.HttpsMethod,
                    Hsts = first.Hsts,
                    CertificateName = first.CertName,
                    SslPolicy = first.SslPolicy,
                    Http2Enabled = first.Http2Enabled,
                    ExternalHttpsPort = first.ExternalHttpsPort,
                    EnableHttpOnMissingCert = first.EnableHttpOnMissingCert,
                    TrustDefaultCert = first.TrustDefaultCert,
                }
                : null;

            RouteTransforms? transforms =
                first.PathRemovePrefix is { Length: > 0 } || first.PathAddPrefix is { Length: > 0 }
                    ? new RouteTransforms { PathRemovePrefix = first.PathRemovePrefix, PathAddPrefix = first.PathAddPrefix }
                    : null;

            return new RouteRule
            {
                HostPattern = host,
                PathPrefix = first.PathPrefix,
                Priority = first.Priority,
                ClusterId = host,
                Tls = tls,
                Auth = first.Auth,
                ClientCertificate = first.ClientCertificate,
                MaxRequestBodySize = first.MaxRequestBodySize,
                InternalOnly = first.InternalOnly,
                ServerTokens = first.ServerTokens,
                Transforms = transforms,
            };
        }

        public Cluster BuildCluster(string host, DockerDiscoveryOptions options) =>
            new()
            {
                Id = host,
                Endpoints = endpoints.Select(options),
                LoadBalancingPolicy = first.LoadBalancingPolicy ?? LoadBalancingPolicy.RoundRobin,
                SessionAffinityPolicy = first.SessionAffinityPolicy ?? SessionAffinityPolicy.None,
                RequestTimeout = first.ProxyTimeout,
                Http2Only = first.Http2,
                MaxConnectionsPerServer = first.MaxConnectionsPerServer,
            };
    }

    private sealed class MultiportGroup(string host, string path, string? dest, ContainerLabelConfig common)
    {
        private readonly EndpointSet endpoints = new();

        private static bool LetsEncryptCovers(string? letsEncryptHost, string host) =>
            letsEncryptHost is { Length: > 0 } list
            && list.Split(',').Any(candidate => string.Equals(candidate.Trim(), host, StringComparison.OrdinalIgnoreCase));

        public void Add(ContainerInfo container, MultiportEntry entry) =>
            endpoints.Add(container, entry.Scheme, entry.Port);

        public RouteRule BuildRoute(string clusterId)
        {
            string? routePath = RoutePath(path);
            HostTlsMetadata? tls = LetsEncryptCovers(common.LetsEncryptHost, host) || common.CertName is { Length: > 0 }
                ? new HostTlsMetadata
                {
                    CertificateHost = host,
                    ContactEmail = common.LetsEncryptEmail,
                    ChallengeType = common.ChallengeType,
                    Method = common.HttpsMethod,
                    Hsts = common.Hsts,
                    CertificateName = common.CertName,
                    SslPolicy = common.SslPolicy,
                    Http2Enabled = common.Http2Enabled,
                    ExternalHttpsPort = common.ExternalHttpsPort,
                    EnableHttpOnMissingCert = common.EnableHttpOnMissingCert,
                    TrustDefaultCert = common.TrustDefaultCert,
                }
                : null;

            // VIRTUAL_DEST strips the matched path prefix and, for a non-root dest, prepends the destination.
            (string? remove, string? add) = PathRewrite.Resolve(dest, routePath);
            RouteTransforms? transforms = remove is { Length: > 0 } || add is { Length: > 0 }
                ? new RouteTransforms { PathRemovePrefix = remove, PathAddPrefix = add }
                : null;

            return new RouteRule
            {
                HostPattern = host,
                PathPrefix = routePath,
                Priority = common.Priority,
                ClusterId = clusterId,
                Tls = tls,
                Auth = common.Auth,
                ClientCertificate = common.ClientCertificate,
                MaxRequestBodySize = common.MaxRequestBodySize,
                InternalOnly = common.InternalOnly,
                ServerTokens = common.ServerTokens,
                Transforms = transforms,
            };
        }

        public Cluster BuildCluster(string clusterId, DockerDiscoveryOptions options) =>
            new()
            {
                Id = clusterId,
                Endpoints = endpoints.Select(options),
                LoadBalancingPolicy = common.LoadBalancingPolicy ?? LoadBalancingPolicy.RoundRobin,
                SessionAffinityPolicy = common.SessionAffinityPolicy ?? SessionAffinityPolicy.None,
                RequestTimeout = common.ProxyTimeout,
                MaxConnectionsPerServer = common.MaxConnectionsPerServer,
            };
    }
}
