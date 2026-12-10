namespace DockYarp.Tls.Tests;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;
using DockYarp.Core.Stores;
using DockYarp.Tls;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Tests for <see cref="CertificateProvisioningService"/> using a fake ACME client.</summary>
public sealed class CertificateProvisioningServiceTests
{
    /// <summary>A host declaring TLS metadata and no certificate gets one provisioned and stored.</summary>
    [Test]
    public async Task AcquiresMissingCertificate()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        FakeAcmeClient acme = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("app.local").Should().NotBeNull();
        acme.RequestCount("app.local").Should().Be(1);
    }

    /// <summary>A host whose certificate was removed (the ACME-revocation flow's own store cleanup) is treated
    /// as needing provisioning again on the next reconcile pass — proves <c>NeedsCertificate</c>'s existing
    /// null-check is sufficient for post-revocation re-provisioning, without any new reconcile logic.</summary>
    [Test]
    public async Task ReprovisionsAfterCertificateIsRemoved()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        certificates.Save("app.local", new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned("app.local"), []));
        FakeAcmeClient acme = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        certificates.Remove("app.local").Should().BeTrue();
        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("app.local").Should().NotBeNull();
        acme.RequestCount("app.local").Should().Be(1, "the removed certificate must be re-provisioned, not skipped");
    }

    /// <summary>A wildcard host (*.example.com) is stored under its parent domain, matching
    /// SniCertificateSelector's existing wildcard-fallback lookup — not under the literal "*.example.com" key.</summary>
    [Test]
    public async Task WildcardHostIsStoredUnderParentDomain()
    {
        RouteConfigStore routes = new();
        routes.Apply(
            [
                new RouteRule
                {
                    HostPattern = "*.example.com",
                    ClusterId = "wild",
                    Tls = new HostTlsMetadata
                    {
                        CertificateHost = "*.example.com",
                        ContactEmail = "a@example.com",
                        ChallengeType = AcmeChallengeType.Dns01,
                    },
                },
            ],
            []);
        FakeCertificateStore certificates = new();
        FakeAcmeClient acme = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("example.com").Should().NotBeNull("the wildcard identifier is stored under its parent domain");
        certificates.Find("*.example.com").Should().BeNull("never under the literal wildcard string");
        acme.RequestCount("*.example.com").Should().Be(1, "the ACME order still requests the literal wildcard identifier");
    }

    /// <summary>A certificate within the renewal margin is renewed.</summary>
    [Test]
    public async Task RenewsCertificateNearExpiry()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        certificates.Save("app.local", new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned("app.local"), []));
        FakeAcmeClient acme = new();

        // A very large margin forces the existing (1-year) certificate to be treated as near expiry.
        CertificateProvisioningService service =
            Service(routes, certificates, acme, new TlsOptions { RenewBeforeExpiry = TimeSpan.FromDays(500) });

        await service.ReconcileAsync(CancellationToken.None);

        acme.RequestCount("app.local").Should().Be(1);
    }

    /// <summary>A host without TLS metadata is not provisioned.</summary>
    [Test]
    public async Task IgnoresHostsWithoutTlsMetadata()
    {
        RouteConfigStore routes = new();
        routes.Apply([new RouteRule { HostPattern = "open.local", ClusterId = "open" }], []);
        FakeCertificateStore certificates = new();
        FakeAcmeClient acme = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("open.local").Should().BeNull();
    }

    /// <summary>Two hosts whose ACME requests each wait for the other to start are both provisioned — proving
    /// provisioning runs concurrently (a sequential pass would leave the first host waiting and failing).</summary>
    [Test]
    public async Task ProvisionsHostsConcurrently()
    {
        RouteConfigStore routes = StoreWithTlsHosts("a.local", "b.local");
        FakeCertificateStore certificates = new();
        RendezvousAcmeClient acme = new("a.local");
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("a.local").Should().NotBeNull();
        certificates.Find("b.local").Should().NotBeNull();
    }

    /// <summary>A DNS-01 host whose RFC 2136 configuration is missing fails on its own — real behavior:
    /// <see cref="Rfc2136DnsChallengeProvider"/> validates configuration lazily, on first use, so only the
    /// host that actually requests DNS-01 is affected — while an unrelated HTTP-01 host in the same pass
    /// still provisions normally.</summary>
    [Test]
    public async Task MisconfiguredDns01HostFailsAloneWhileOthersProvisionNormally()
    {
        RouteConfigStore routes = new();
        routes.Apply(
            [
                new RouteRule
                {
                    HostPattern = "dns01.local",
                    ClusterId = "dns01",
                    Tls = new HostTlsMetadata
                    {
                        CertificateHost = "dns01.local",
                        ContactEmail = "a@example.com",
                        ChallengeType = AcmeChallengeType.Dns01,
                    },
                },
                new RouteRule
                {
                    HostPattern = "http01.local",
                    ClusterId = "http01",
                    Tls = new HostTlsMetadata { CertificateHost = "http01.local", ContactEmail = "a@example.com" },
                },
            ],
            []);
        FakeCertificateStore certificates = new();

        // Mirrors Rfc2136DnsChallengeProvider's real behavior: it only throws for a host that actually
        // reaches the DNS-01 branch — an HTTP-01 host never touches it.
        PerHostFailureAcmeClient acme = new(failingHost: "dns01.local");
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions());

        await service.ReconcileAsync(CancellationToken.None);

        certificates.Find("dns01.local").Should().BeNull("misconfigured DNS-01 must fail, not silently succeed");
        certificates.Find("http01.local").Should().NotBeNull("an unrelated HTTP-01 host must be unaffected");
    }

    /// <summary>A host that fails once then succeeds logs the transient failure at Warning (not Error) and is provisioned.</summary>
    [Test]
    public async Task TransientFailureIsLoggedAsWarning()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        ScriptedAcmeClient acme = new(1); // attempt 1 fails, attempt 2 succeeds
        CapturingLogger logger = new();
        ManualTimeProvider clock = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions(), new Extras(logger, clock));

        await service.ReconcileAsync(CancellationToken.None); // fails (transient)
        clock.Advance(TimeSpan.FromHours(1)); // past the backoff
        await service.ReconcileAsync(CancellationToken.None); // succeeds

        certificates.Find("app.local").Should().NotBeNull();
        logger.Entries.Should().Contain((LogLevel.Warning, 5));
        logger.Entries.Should().NotContain(entry => entry.Level == LogLevel.Error);
    }

    /// <summary>A host that keeps failing escalates to Error once the transient threshold is exceeded.</summary>
    [Test]
    public async Task PersistentFailureEscalatesToError()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        FailingAcmeClient acme = new();
        CapturingLogger logger = new();
        ManualTimeProvider clock = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, new TlsOptions(), new Extras(logger, clock));

        // Threshold is 2: the first two consecutive failures are Warnings, the third escalates to Error.
        await service.ReconcileAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1));
        await service.ReconcileAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1));
        await service.ReconcileAsync(CancellationToken.None);

        logger.Entries.Count(entry => entry == (LogLevel.Warning, 5)).Should().Be(2);
        logger.Entries.Should().Contain((LogLevel.Error, 2));
    }

    /// <summary>A success resets the counter, so a later failure is transient (Warning) again, not Error.</summary>
    [Test]
    public async Task SuccessResetsTheConsecutiveFailureCounter()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FakeCertificateStore certificates = new();
        ScriptedAcmeClient acme = new(1, 3); // fail, succeed, fail
        CapturingLogger logger = new();

        // A large renewal margin keeps the host "due" every pass, so it is re-attempted even after a success.
        ManualTimeProvider clock = new();
        CertificateProvisioningService service =
            Service(routes, certificates, acme, new TlsOptions { RenewBeforeExpiry = TimeSpan.FromDays(500) }, new Extras(logger, clock));

        await service.ReconcileAsync(CancellationToken.None); // fail  → Warning (attempt 1)
        clock.Advance(TimeSpan.FromHours(1));
        await service.ReconcileAsync(CancellationToken.None); // succeed → counter cleared
        await service.ReconcileAsync(CancellationToken.None); // fail  → Warning again (attempt 1), not Error

        logger.Entries.Count(entry => entry == (LogLevel.Warning, 5)).Should().Be(2);
        logger.Entries.Should().NotContain(entry => entry.Level == LogLevel.Error);
    }

    /// <summary>A host that just failed is not re-ordered by a pass inside its backoff, but is once it elapses.</summary>
    [Test]
    public async Task FailedHostIsNotRetriedWithinTheBackoff()
    {
        RouteConfigStore routes = StoreWithTlsHost();
        FailingAcmeClient acme = new();
        ManualTimeProvider clock = new();
        CertificateProvisioningService service = Service(
            routes, new FakeCertificateStore(), acme, new TlsOptions(), new Extras(Clock: clock));

        await service.ReconcileAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(30));
        await service.ReconcileAsync(CancellationToken.None);

        acme.Attempts.Should().Be(1, "a pass within the 1-minute backoff must not place a new ACME order");

        clock.Advance(TimeSpan.FromSeconds(31));
        await service.ReconcileAsync(CancellationToken.None);

        acme.Attempts.Should().Be(2, "the host is retried once its backoff has elapsed");
    }

    /// <summary>The backoff doubles per consecutive failure and is capped at one hour.</summary>
    [TestCase(1, 1)]
    [TestCase(2, 2)]
    [TestCase(3, 4)]
    [TestCase(6, 32)]
    [TestCase(7, 60)]
    [TestCase(1000, 60)]
    public void BackoffDoublesAndIsCapped(int failureCount, int expectedMinutes) =>
        CertificateProvisioningService.Backoff(failureCount).Should().Be(TimeSpan.FromMinutes(expectedMinutes));

    /// <summary>A TLS host whose route appears after startup is provisioned on the route change, not the timer.</summary>
    [Test]
    public async Task RouteAddedAfterStartupIsProvisionedWithoutWaitingForTheTimer()
    {
        RouteConfigStore routes = new();
        FakeCertificateStore certificates = new();
        CertificateProvisioningService service = Service(routes, certificates, new FakeAcmeClient(), LoopOptions());

        await service.StartAsync(CancellationToken.None);
        try
        {
            AddTlsHost(routes, "late.local");

            await WaitUntilAsync(() => certificates.Find("late.local") is not null);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Several route changes inside the debounce window are handled by a single pass.</summary>
    [Test]
    public async Task BurstOfRouteChangesIsCoalescedIntoOnePass()
    {
        CountingRouteConfigStore routes = new();
        CertificateProvisioningService service = Service(
            routes, new FakeCertificateStore(), new FakeAcmeClient(), LoopOptions(debounceMilliseconds: 300));

        await service.StartAsync(CancellationToken.None);
        try
        {
            await WaitUntilAsync(() => routes.Passes == 1); // startup pass
            for (int i = 0; i < 5; i++)
            {
                AddTlsHost(routes.Inner, $"burst{i}.local");
            }

            await WaitUntilAsync(() => routes.Passes == 2);
            await Task.Delay(TimeSpan.FromMilliseconds(600));

            routes.Passes.Should().Be(2, "five changes inside one debounce window must yield one pass");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    /// <summary>Changes during a running pass neither start an overlapping pass nor get lost: exactly one
    /// follow-up pass runs once the first completes.</summary>
    [Test]
    public async Task ChangesDuringAPassCauseExactlyOneFollowUpPass()
    {
        CountingRouteConfigStore routes = new();
        AddTlsHost(routes.Inner, "slow.local");
        GatedAcmeClient acme = new();
        FakeCertificateStore certificates = new();
        CertificateProvisioningService service = Service(routes, certificates, acme, LoopOptions());

        await service.StartAsync(CancellationToken.None);
        try
        {
            await acme.Started.WaitAsync(TimeSpan.FromSeconds(5)); // startup pass is blocked inside the ACME call
            AddTlsHost(routes.Inner, "a.local");
            AddTlsHost(routes.Inner, "b.local");
            await Task.Delay(TimeSpan.FromMilliseconds(300)); // well past the 50 ms debounce

            routes.Passes.Should().Be(1, "no pass may start while the previous one is still running");

            acme.Release();
            await WaitUntilAsync(() => certificates.Find("b.local") is not null);
            await Task.Delay(TimeSpan.FromMilliseconds(300));

            routes.Passes.Should().Be(2, "the changes made during the first pass must yield exactly one follow-up");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    private static TlsOptions LoopOptions(int debounceMilliseconds = 50) => new()
    {
        CheckInterval = TimeSpan.FromHours(1), // never ticks during a test: only route changes can trigger passes
        ProvisioningDebounce = TimeSpan.FromMilliseconds(debounceMilliseconds),
    };

    private static void AddTlsHost(RouteConfigStore routes, string host) =>
        routes.Apply(
            [
                .. routes.Current.Routes,
                new RouteRule
                {
                    HostPattern = host,
                    ClusterId = host,
                    Tls = new HostTlsMetadata { CertificateHost = host, ContactEmail = "a@example.com" },
                },
            ],
            routes.Current.Clusters);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (int elapsed = 0; elapsed < 5000 && !condition(); elapsed += 10)
        {
            await Task.Delay(10);
        }

        condition().Should().BeTrue();
    }

    private static RouteConfigStore StoreWithTlsHost()
    {
        RouteConfigStore routes = new();
        routes.Apply(
            [
                new RouteRule
                {
                    HostPattern = "app.local",
                    ClusterId = "app",
                    Tls = new HostTlsMetadata { CertificateHost = "app.local", ContactEmail = "a@example.com" },
                },
            ],
            []);
        return routes;
    }

    private static RouteConfigStore StoreWithTlsHosts(params string[] hosts)
    {
        RouteConfigStore routes = new();
        routes.Apply(
            [
                .. hosts.Select(host => new RouteRule
                {
                    HostPattern = host,
                    ClusterId = host,
                    Tls = new HostTlsMetadata { CertificateHost = host, ContactEmail = "a@example.com" },
                }),
            ],
            []);
        return routes;
    }

    private static CertificateProvisioningService Service(
        IRouteConfigStore routes,
        FakeCertificateStore certificates,
        IAcmeClient acme,
        TlsOptions options) =>
        Service(routes, certificates, acme, options, new Extras());

    private static CertificateProvisioningService Service(
        IRouteConfigStore routes,
        FakeCertificateStore certificates,
        IAcmeClient acme,
        TlsOptions options,
        Extras extras) =>
        new(
            routes,
            certificates,
            acme,
            new NoReservedCertificateHosts(),
            options,
            extras.Clock ?? TimeProvider.System,
            extras.Logger ?? NullLogger<CertificateProvisioningService>.Instance);

    /// <summary>Optional collaborators, bundled to keep the factory within the 5-parameter guideline.</summary>
    /// <param name="Logger">Logger to capture entries with; a null logger when omitted.</param>
    /// <param name="Clock">Clock driving the backoff; the system clock when omitted.</param>
    private sealed record Extras(ILogger<CertificateProvisioningService>? Logger = null, TimeProvider? Clock = null);

    /// <summary>A clock that only moves when told to; timers still use the system clock (not needed for the
    /// backoff tests, which call <see cref="CertificateProvisioningService.ReconcileAsync"/> directly).</summary>
    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan delta) => now += delta;
    }

    /// <summary>A route store that counts provisioning passes (each pass reads <see cref="Current"/> exactly once).</summary>
    private sealed class CountingRouteConfigStore : IRouteConfigStore
    {
        private int passes;

        public event EventHandler? Changed
        {
            add => Inner.Changed += value;
            remove => Inner.Changed -= value;
        }

        public RouteConfigStore Inner { get; } = new();

        public int Passes => Volatile.Read(ref passes);

        public RouteConfigSnapshot Current
        {
            get
            {
                Interlocked.Increment(ref passes);
                return Inner.Current;
            }
        }

        public RouteConfigSnapshot Apply(ImmutableArray<RouteRule> routes, ImmutableArray<Cluster> clusters) =>
            Inner.Apply(routes, clusters);
    }

    /// <summary>An ACME client whose requests block until <see cref="Release"/> is called.</summary>
    private sealed class GatedAcmeClient : IAcmeClient
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => started.Task;

        public void Release() => gate.TrySetResult();

        public async Task<LoadedCertificate> RequestCertificateAsync(
            string host, string? email, AcmeChallengeType challengeType, CancellationToken cancellationToken)
        {
            started.TrySetResult();
            await gate.Task.WaitAsync(cancellationToken);
            return new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned(host), []);
        }

        public Task RevokeCertificateAsync(
            string host, string? email, X509Certificate2 certificate, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>Captures the level and event id of each log entry.</summary>
    private sealed class CapturingLogger : ILogger<CertificateProvisioningService>
    {
        public List<(LogLevel Level, int EventId)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, eventId.Id));
    }

    /// <summary>An ACME client that fails on the given 1-based attempt numbers and succeeds on the others.</summary>
    private sealed class ScriptedAcmeClient(params int[] failingAttempts) : IAcmeClient
    {
        private readonly HashSet<int> failing = [.. failingAttempts];
        private int attempts;

        public Task<LoadedCertificate> RequestCertificateAsync(
            string host, string? email, AcmeChallengeType challengeType, CancellationToken cancellationToken)
        {
            int attempt = Interlocked.Increment(ref attempts);
            return failing.Contains(attempt)
                ? Task.FromException<LoadedCertificate>(new TimeoutException("Timed out waiting for ACME authorization."))
                : Task.FromResult(new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned(host), []));
        }

        public Task RevokeCertificateAsync(
            string host, string? email, X509Certificate2 certificate, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>An ACME client that fails only for one named host (an <see cref="InvalidOperationException"/>,
    /// matching what a misconfigured <see cref="Rfc2136DnsChallengeProvider"/> throws) and succeeds for every
    /// other host.</summary>
    private sealed class PerHostFailureAcmeClient(string failingHost) : IAcmeClient
    {
        public Task<LoadedCertificate> RequestCertificateAsync(
            string host, string? email, AcmeChallengeType challengeType, CancellationToken cancellationToken) =>
            string.Equals(host, failingHost, StringComparison.OrdinalIgnoreCase)
                ? Task.FromException<LoadedCertificate>(new InvalidOperationException("DNS-01 requires Tls:DnsUpdateServer..."))
                : Task.FromResult(new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned(host), []));

        public Task RevokeCertificateAsync(
            string host, string? email, X509Certificate2 certificate, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>An ACME client that always fails with a transient-looking timeout.</summary>
    private sealed class FailingAcmeClient : IAcmeClient
    {
        private int attempts;

        public int Attempts => Volatile.Read(ref attempts);

        public Task<LoadedCertificate> RequestCertificateAsync(
            string host, string? email, AcmeChallengeType challengeType, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref attempts);
            return Task.FromException<LoadedCertificate>(new TimeoutException("Timed out waiting for ACME authorization."));
        }

        public Task RevokeCertificateAsync(
            string host, string? email, X509Certificate2 certificate, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    /// <summary>A fake ACME client where each of two hosts waits for the other to start, so both requests
    /// complete only when provisioning runs them concurrently.</summary>
    private sealed class RendezvousAcmeClient(string firstHost) : IAcmeClient
    {
        private readonly TaskCompletionSource firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource secondStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<LoadedCertificate> RequestCertificateAsync(
            string host, string? email, AcmeChallengeType challengeType, CancellationToken cancellationToken)
        {
            // Each host signals its arrival and waits for the other's; a generous timeout keeps a sequential
            // regression from hanging the test (the blocked host times out and fails instead of both passing).
            if (string.Equals(host, firstHost, StringComparison.OrdinalIgnoreCase))
            {
                firstStarted.TrySetResult();
                await secondStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            else
            {
                secondStarted.TrySetResult();
                await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }

            return new LoadedCertificate(DefaultCertificateFactory.CreateSelfSigned(host), []);
        }

        public Task RevokeCertificateAsync(
            string host, string? email, X509Certificate2 certificate, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
