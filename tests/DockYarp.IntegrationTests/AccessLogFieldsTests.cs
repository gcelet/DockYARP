namespace DockYarp.IntegrationTests;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

using AwesomeAssertions;

using DockYarp.App.Observability;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

/// <summary>Tests for <see cref="AccessLogFields"/>.</summary>
public sealed class AccessLogFieldsTests
{
    private static readonly IReadOnlyList<KeyValuePair<string, object>> Catalog =
    [
        new("Method", "GET"),
        new("Host", "app.local"),
        new("Path", "/api/orders"),
        new("StatusCode", 200),
        new("ElapsedMs", 12.5),
    ];

    /// <summary>A custom selection returns exactly those fields, in the configured order.</summary>
    [Test]
    public void SelectsExactlyTheConfiguredFieldsInOrder()
    {
        IReadOnlyList<KeyValuePair<string, object>> selected = AccessLogFields.Select(Catalog, ["Path", "StatusCode"]);

        selected.Select(entry => entry.Key).Should().Equal("Path", "StatusCode");
        selected.Select(entry => entry.Value).Should().Equal("/api/orders", 200);
    }

    /// <summary>Unknown field names are skipped; matching is case-insensitive and emits the canonical name.</summary>
    [Test]
    public void SkipsUnknownFieldsAndMatchesCaseInsensitively()
    {
        IReadOnlyList<KeyValuePair<string, object>> selected =
            AccessLogFields.Select(Catalog, ["path", "bogus", "method"]);

        selected.Select(entry => entry.Key).Should().Equal("Path", "Method");
    }

    /// <summary>An IPv4-mapped address is written as plain IPv4; other addresses are unchanged.</summary>
    /// <param name="input">The client address as Kestrel reports it.</param>
    /// <param name="expected">The logged form.</param>
    [TestCase("::ffff:203.0.113.7", "203.0.113.7")]
    [TestCase("203.0.113.7", "203.0.113.7")]
    [TestCase("2001:db8::7", "2001:db8::7")]
    public void FormatAddressNormalizesIpv4MappedAddresses(string input, string expected) =>
        AccessLogFields.FormatAddress(IPAddress.Parse(input)).Should().Be(expected);

    /// <summary>An unknown client address is written as an empty string.</summary>
    [Test]
    public void FormatAddressOfUnknownIsEmpty() => AccessLogFields.FormatAddress(null).Should().BeEmpty();

    /// <summary>The <c>RemoteIp</c> catalog field uses the normalized form.</summary>
    [Test]
    public void BuildNormalizesRemoteIp()
    {
        DefaultHttpContext context = new();
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.7");

        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(context, 1.0);

        catalog.Single(entry => entry.Key == "RemoteIp").Value.Should().Be("203.0.113.7");
    }

    /// <summary>Configured excluded prefixes are the whole list, not appended to a default.</summary>
    [Test]
    public void ConfiguredExcludedPrefixesAreTheWholeList()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["AccessLog:ExcludedPathPrefixes:0"] = "/static",
            })
            .Build();
        AccessLogOptions options = new();

        configuration.GetSection("AccessLog").Bind(options);

        options.ExcludedPathPrefixes.Should().Equal("/static");
    }

    /// <summary>The catalog built from a request exposes the canonical field names.</summary>
    [Test]
    public void BuildExposesCanonicalFields()
    {
        DefaultHttpContext context = new();
        context.Request.Method = "POST";
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("app.local");
        context.Request.Path = "/orders";
        context.Response.StatusCode = 201;

        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(context, 8.0);

        catalog.Select(entry => entry.Key).Should().Equal(AccessLogFields.Names);
        catalog.Single(entry => entry.Key == "Method").Value.Should().Be("POST");
        catalog.Single(entry => entry.Key == "StatusCode").Value.Should().Be(201);
    }
}
