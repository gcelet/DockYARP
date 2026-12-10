namespace DockYarp.Tls;

using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

using DockYarp.Core.Interfaces;
using DockYarp.Core.Models;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

/// <summary>Acquires and renews certificates for hosts declaring TLS metadata.</summary>
/// <remarks>Reconciles on start, after each route change (debounced by <see cref="TlsOptions.ProvisioningDebounce"/>)
/// and on the <see cref="TlsOptions.CheckInterval"/> timer; each pass provisions missing certificates and renews
/// those near expiry via <see cref="IAcmeClient"/>. Passes never overlap, and a host that keeps failing is retried
/// with a capped exponential backoff so route churn cannot turn into an ACME order storm.</remarks>
/// <param name="store">The routing store (source of desired hosts).</param>
/// <param name="certificates">The certificate store.</param>
/// <param name="acme">The ACME client.</param>
/// <param name="reserved">Non-route hosts to provision as well (for example the dedicated admin host).</param>
/// <param name="options">TLS options.</param>
/// <param name="timeProvider">Clock for the backoff, the debounce delay and the periodic timer.</param>
/// <param name="logger">Logger.</param>
public sealed class CertificateProvisioningService(
    IRouteConfigStore store,
    ICertificateStore certificates,
    IAcmeClient acme,
    IReservedCertificateHosts reserved,
    TlsOptions options,
    TimeProvider timeProvider,
    ILogger<CertificateProvisioningService> logger) : BackgroundService
{
    // Bounded so concurrent ACME orders do not trip the authority's rate limits.
    private const int MaxConcurrentProvisions = 8;

    // The first consecutive per-host failures are treated as transient (Warning, no stack trace) — this silences the
    // common startup validation race, which the next pass resolves — before a persistent failure escalates to Error.
    private const int TransientFailureThreshold = 2;

    // Sized against Let's Encrypt's failed-validation limit (5 per hostname per hour): 1, 2, 4, 8 ... min, capped.
    private static readonly TimeSpan BackoffBase = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan BackoffCap = TimeSpan.FromHours(1);

    // Per-host consecutive failures and earliest next attempt; removed on success. Concurrent because a pass
    // provisions hosts in parallel (distinct keys per pass, but the map itself must be thread-safe).
    private readonly ConcurrentDictionary<string, FailureState> failures = new(StringComparer.OrdinalIgnoreCase);

    // Capacity 1 + DropWrite: a full channel already means "a pass is pending", so extra route changes coalesce.
    private readonly Channel<bool> signals = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Performs one provisioning/renewal pass.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the pass finishes.</returns>
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "One host's provisioning failure must be logged and must not stop the others or crash the service.")]
    public Task ReconcileAsync(CancellationToken cancellationToken)
    {
        RouteConfigSnapshot snapshot = store.Current;
        ParallelOptions parallelOptions = new()
        {
            MaxDegreeOfParallelism = MaxConcurrentProvisions,
            CancellationToken = cancellationToken,
        };

        // Provision hosts concurrently (bounded) so one host's slow/failing ACME validation does not block the
        // others. Per-host failures stay isolated; cancellation propagates so a shutdown stops the pass.
        return Parallel.ForEachAsync(TlsDomains.Desired(snapshot, reserved.Reserved), parallelOptions, async (desired, token) =>
        {
            // A wildcard identifier (*.example.com) is stored under its parent domain (example.com),
            // matching SniCertificateSelector's existing wildcard-fallback lookup.
            string storageKey = desired.Host.StartsWith("*.", StringComparison.Ordinal)
                ? desired.Host[2..]
                : desired.Host;

            if (!NeedsCertificate(storageKey) || IsBackedOff(desired.Host))
            {
                return;
            }

            try
            {
                LoadedCertificate certificate = await acme
                    .RequestCertificateAsync(desired.Host, desired.Email, desired.ChallengeType, token)
                    .ConfigureAwait(false);

                certificates.Save(storageKey, certificate);
                failures.TryRemove(desired.Host, out _);
                TlsLog.CertificateProvisioned(logger, desired.Host);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception)
            {
                LogProvisioningFailure(desired.Host, exception);
            }
        });
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Subscribed before the startup pass so a snapshot published while it runs still triggers a follow-up pass.
        store.Changed += OnRoutesChanged;
        try
        {
            // Kept even though discovery has usually not published routes yet: reserved hosts (e.g. the admin host)
            // are not route-driven. Route hosts are picked up by the pass the first snapshot triggers.
            await ReconcileAsync(stoppingToken).ConfigureAwait(false);
            await RunLoopAsync(stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutdown requested.
        }
        finally
        {
            store.Changed -= OnRoutesChanged;
        }
    }

    private async Task RunLoopAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(options.CheckInterval, timeProvider);

        // PeriodicTimer allows a single outstanding wait, so each pending task is kept until it completes.
        Task<bool> tick = NextTick(timer, stoppingToken);
        Task<bool> signal = NextSignal(stoppingToken);
        while (true)
        {
            Task<bool> completed = await Task.WhenAny(tick, signal).ConfigureAwait(false);
            if (completed == tick)
            {
                if (!await tick.ConfigureAwait(false))
                {
                    return;
                }

                tick = NextTick(timer, stoppingToken);
            }
            else
            {
                await signal.ConfigureAwait(false);

                // Fixed window after the first change, not sliding: under a crash-looping container a sliding window
                // could postpone provisioning forever. Discovery already coalesces Docker event bursts upstream.
                await Task.Delay(options.ProvisioningDebounce, timeProvider, stoppingToken).ConfigureAwait(false);
            }

            // Drained before the pass, so a change raised during the pass refills the channel and yields exactly one
            // follow-up pass.
            signals.Reader.TryRead(out _);
            if (signal.IsCompleted)
            {
                signal = NextSignal(stoppingToken);
            }

            await ReconcileAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private static Task<bool> NextTick(PeriodicTimer timer, CancellationToken cancellationToken) =>
        timer.WaitForNextTickAsync(cancellationToken).AsTask();

    private Task<bool> NextSignal(CancellationToken cancellationToken) =>
        signals.Reader.WaitToReadAsync(cancellationToken).AsTask();

    private void OnRoutesChanged(object? sender, EventArgs e) => _ = signals.Writer.TryWrite(true);

    private bool IsBackedOff(string host)
    {
        if (!failures.TryGetValue(host, out FailureState state) || timeProvider.GetUtcNow() >= state.RetryAt)
        {
            return false;
        }

        TlsLog.ProvisioningBackedOff(logger, host, state.Count, state.RetryAt);
        return true;
    }

    // A per-host failure the reconcile loop retries is logged as transient (Warning, no stack trace) until it persists
    // past the threshold, at which point it escalates to Error with the exception (a genuine, actionable failure).
    private void LogProvisioningFailure(string host, Exception exception)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        FailureState state = failures.AddOrUpdate(
            host,
            static (_, at) => new FailureState(1, at + Backoff(1)),
            static (_, previous, at) => new FailureState(previous.Count + 1, at + Backoff(previous.Count + 1)),
            now);

        if (state.Count <= TransientFailureThreshold)
        {
            TlsLog.ProvisioningRetrying(logger, host, state.Count, exception.Message);
        }
        else
        {
            TlsLog.ProvisioningFailed(logger, host, exception);
        }
    }

    /// <summary>Gets the delay before the next attempt after <paramref name="failureCount"/> consecutive failures.</summary>
    /// <param name="failureCount">The number of consecutive failures, starting at 1.</param>
    /// <returns><c>1 min × 2^(failureCount − 1)</c>, capped at 1 hour.</returns>
    internal static TimeSpan Backoff(int failureCount)
    {
        // 2^6 min already exceeds the cap; clamping the exponent also avoids overflow on long failure streaks.
        int exponent = Math.Clamp(failureCount - 1, 0, 6);
        TimeSpan delay = BackoffBase * (1 << exponent);
        return delay < BackoffCap ? delay : BackoffCap;
    }

    private bool NeedsCertificate(string host)
    {
        LoadedCertificate? existing = certificates.Find(host);
        if (existing is null)
        {
            return true;
        }

        return existing.Leaf.NotAfter.ToUniversalTime() - DateTime.UtcNow <= options.RenewBeforeExpiry;
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly record struct FailureState(int Count, DateTimeOffset RetryAt);
}
