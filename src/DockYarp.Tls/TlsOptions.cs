namespace DockYarp.Tls;

using System;

/// <summary>Options for TLS/ACME certificate provisioning.</summary>
public sealed class TlsOptions
{
    /// <summary>Gets or sets the directory holding certificate files (PFX).</summary>
    public string CertificateDirectory { get; set; } = "certs";

    /// <summary>Gets or sets the default ACME contact email used when a host declares none.</summary>
    public string? ContactEmail { get; set; }

    /// <summary>Gets or sets the ACME directory URI (defaults to the Let's Encrypt staging endpoint).</summary>
    public Uri AcmeDirectoryUri { get; set; } = new("https://acme-staging-v02.api.letsencrypt.org/directory");

    /// <summary>Gets or sets a value indicating whether the ACME terms of service are accepted.</summary>
    public bool AcceptTermsOfService { get; set; }

    /// <summary>Gets or sets how long before expiry a certificate is renewed.</summary>
    public TimeSpan RenewBeforeExpiry { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Gets or sets the interval between periodic provisioning/renewal checks.</summary>
    /// <remarks>New hosts are provisioned on route changes (see <see cref="ProvisioningDebounce"/>); this timer is
    /// the renewal and safety-net cadence.</remarks>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromHours(12);

    /// <summary>Gets or sets how long to wait after a route change before running a provisioning pass.</summary>
    /// <remarks>Route changes arriving within this window are handled by one pass, so a <c>docker compose up</c>
    /// of many services does not start one pass per service.</remarks>
    public TimeSpan ProvisioningDebounce { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets or sets a value indicating whether the ACME HTTP-01 challenge path is served.</summary>
    /// <remarks>Default <see langword="true"/>. When <see langword="false"/>, the challenge path returns 404.</remarks>
    public bool Http01ChallengeEnabled { get; set; } = true;

    /// <summary>Gets or sets the minimum accepted TLS version (default TLS 1.2).</summary>
    public TlsVersion MinimumTlsVersion { get; set; } = TlsVersion.Tls12;

    /// <summary>Gets or sets a named TLS posture preset (<c>Mozilla-Modern</c>/<c>Intermediate</c>/<c>Old</c>).</summary>
    /// <remarks>
    /// A preset sets the minimum TLS version and a default cipher-suite list; an explicit <see cref="CipherSuites"/>
    /// overrides the preset's ciphers. An unset or unrecognized value leaves the configured values unchanged.
    /// </remarks>
    public string? SslPolicy { get; set; }

    /// <summary>Gets or sets the enabled HTTP protocols for the endpoints (default <c>Http1AndHttp2</c>).</summary>
    public string HttpProtocols { get; set; } = "Http1AndHttp2";

    /// <summary>Gets or sets an optional cipher-suite allow-list (applied on Linux/macOS only).</summary>
    public string[]? CipherSuites { get; set; }

    /// <summary>Gets or sets the path to a client CA certificate (PEM) enabling mutual TLS; <see langword="null"/> disables it.</summary>
    public string? ClientCaCertificatePath { get; set; }

    /// <summary>Gets or sets the path to a certificate revocation list (PEM) checked alongside the client CA.</summary>
    /// <remarks>Opt-in (default <see langword="null"/> — no revocation check, unchanged prior behavior). Global,
    /// matching <see cref="ClientCaCertificatePath"/>'s own scope — DockYarp has no per-host client-CA mechanism
    /// to extend with a per-host CRL.</remarks>
    public string? ClientCrlPath { get; set; }

    /// <summary>Gets or sets a passphrase that encrypts every stored certificate's private key at rest.</summary>
    /// <remarks>Opt-in (default <see langword="null"/> — unchanged plain PEM behavior). Protects the key against
    /// someone with filesystem/volume/backup access only; it does <b>not</b> defend against the admin
    /// dashboard's certificate-download feature, since DockYarp must decrypt the key itself, automatically, at
    /// startup, to serve TLS — whoever can reach the dashboard is, in practice, in the same trust domain as
    /// whatever holds this passphrase. See <see cref="PreviousPrivateKeyEncryptionPassphrase"/> for rotating it
    /// without stranding already-encrypted keys.</remarks>
    public string? PrivateKeyEncryptionPassphrase { get; set; }

    /// <summary>Gets or sets a fallback passphrase tried when a stored key doesn't decrypt with
    /// <see cref="PrivateKeyEncryptionPassphrase"/>.</summary>
    /// <remarks>Opt-in (default <see langword="null"/>). Set this to the outgoing value while rotating
    /// <see cref="PrivateKeyEncryptionPassphrase"/> to a new one, so already-encrypted keys keep loading until
    /// they are next rewritten (a renewal, or the dashboard's explicit re-encryption action).</remarks>
    public string? PreviousPrivateKeyEncryptionPassphrase { get; set; }

    /// <summary>Gets or sets the RFC 2136 DNS server (<c>host</c> or <c>host:port</c>, default port 53) that
    /// accepts dynamic updates for ACME DNS-01 challenges.</summary>
    /// <remarks>Opt-in (default <see langword="null"/>) — required only for a host using
    /// <c>DOCKYARP_ACME_CHALLENGE=dns-01</c>. Global, not per-host: DNS infrastructure is an operator-level
    /// concern, matching <see cref="ClientCaCertificatePath"/>'s existing global scope.</remarks>
    public string? DnsUpdateServer { get; set; }

    /// <summary>Gets or sets the zone apex (e.g. <c>example.com</c>) the RFC 2136 dynamic update targets.</summary>
    public string? DnsUpdateZone { get; set; }

    /// <summary>Gets or sets the TSIG key name authenticating the RFC 2136 update.</summary>
    public string? DnsUpdateTsigKeyName { get; set; }

    /// <summary>Gets or sets the TSIG key secret (base64-encoded) authenticating the RFC 2136 update.</summary>
    public string? DnsUpdateTsigKeySecret { get; set; }

    /// <summary>Gets or sets the TSIG algorithm (default <c>hmac-sha256</c>).</summary>
    public string DnsUpdateTsigAlgorithm { get; set; } = "hmac-sha256";
}
