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

        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(context, 1.0, new SensitiveQueryMasker([]));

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

    /// <summary>Control characters become <c>\xNN</c> escapes.</summary>
    /// <param name="input">The raw value.</param>
    /// <param name="expected">The escaped value.</param>
    [TestCase("/a\nb", "/a\\x0Ab")]
    [TestCase("/a\r\nb", "/a\\x0D\\x0Ab")]
    [TestCase("/a\u001B[31mb", "/a\\x1B[31mb")]
    [TestCase("/a\u0085b", "/a\\x85b")]
    [TestCase("/a\tb", "/a\\x09b")]
    public void EscapeReplacesControlCharacters(string input, string expected) =>
        AccessLogFields.Escape(input).Should().Be(expected);

    /// <summary>A value without control characters is returned as the same instance (no allocation).</summary>
    [Test]
    public void EscapeKeepsOrdinaryValuesAsIs()
    {
        string value = "/api/orders?id=1&x=café\\x0A";

        AccessLogFields.Escape(value).Should().BeSameAs(value);
    }

    /// <summary>Configured masked names add to the built-in ones, in the query and in the referrer.</summary>
    [Test]
    public void ConfiguredMaskedNamesAddToTheBuiltInOnes()
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["AccessLog:MaskedQueryParameters:0"] = "code",
            })
            .Build();
        AccessLogOptions options = new();
        configuration.GetSection("AccessLog").Bind(options);
        DefaultHttpContext context = new();
        context.Request.QueryString = new QueryString("?code=abc&token=def&page=2");
        context.Request.Headers.Referer = "https://app.local/a?token=def&code=abc&b=1";

        IReadOnlyList<KeyValuePair<string, object>> catalog =
            AccessLogFields.Build(context, 1.0, new SensitiveQueryMasker(options.MaskedQueryParameters));

        catalog.Single(entry => entry.Key == "Query").Value.Should().Be("?code=***&token=***&page=2");
        catalog.Single(entry => entry.Key == "Referer").Value.Should().Be("https://app.local/a?token=***&code=***&b=1");
    }

    /// <summary>Request-derived catalog values are escaped.</summary>
    [Test]
    public void BuildEscapesRequestValues()
    {
        DefaultHttpContext context = new();
        context.Request.Path = "/a\nb";
        context.Request.Headers.UserAgent = "agent\u001B";

        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(context, 1.0, new SensitiveQueryMasker([]));

        catalog.Single(entry => entry.Key == "Path").Value.Should().Be("/a\\x0Ab");
        catalog.Single(entry => entry.Key == "UserAgent").Value.Should().Be("agent\\x1B");
    }

    /// <summary>Without the proxy feature, the serving application fields are empty.</summary>
    [Test]
    public void ServingApplicationFieldsAreEmptyWhenNotProxied()
    {
        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(new DefaultHttpContext(), 1.0, new SensitiveQueryMasker([]));

        catalog.Where(entry => entry.Key is "RouteId" or "ClusterId" or "Destination")
            .Select(entry => entry.Value)
            .Should().Equal(string.Empty, string.Empty, string.Empty);
    }

    /// <summary>The entry state renders the <c>key=value</c> line and exposes the selected pairs.</summary>
    [Test]
    public void AccessLogEntryRendersTheLine()
    {
        IReadOnlyList<KeyValuePair<string, object>> selected = AccessLogFields.Select(Catalog, ["Path", "StatusCode"]);

        AccessLogEntry entry = new(selected);

        entry.ToString().Should().Be("Path=/api/orders StatusCode=200");
        AccessLogEntry.Render(entry, null).Should().Be("Path=/api/orders StatusCode=200");
        entry.Should().BeAssignableTo<IReadOnlyCollection<KeyValuePair<string, object>>>();
        entry.Select(pair => pair.Key).Should().Equal("Path", "StatusCode");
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

        IReadOnlyList<KeyValuePair<string, object>> catalog = AccessLogFields.Build(context, 8.0, new SensitiveQueryMasker([]));

        catalog.Select(entry => entry.Key).Should().Equal(AccessLogFields.Names);
        catalog.Single(entry => entry.Key == "Method").Value.Should().Be("POST");
        catalog.Single(entry => entry.Key == "StatusCode").Value.Should().Be(201);
    }
}
