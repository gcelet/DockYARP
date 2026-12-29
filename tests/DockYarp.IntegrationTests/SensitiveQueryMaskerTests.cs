namespace DockYarp.IntegrationTests;

using System.Collections.Generic;

using AwesomeAssertions;

using DockYarp.App.Observability;

/// <summary>Tests for <see cref="SensitiveQueryMasker"/>.</summary>
public sealed class SensitiveQueryMaskerTests
{
    private static IEnumerable<string> BuiltInNames => SensitiveQueryMasker.BuiltInNames;

    /// <summary>Sensitive values are masked; names, order, and other parameters are kept.</summary>
    /// <param name="input">The query string as received.</param>
    /// <param name="expected">The logged query string.</param>
    [TestCase("?page=2&ApiKey=secret&sort=asc", "?page=2&ApiKey=***&sort=asc")]
    [TestCase("?%61pikey=secret", "?%61pikey=***")]
    [TestCase("?token=a&token=b", "?token=***&token=***")]
    [TestCase("?token=a=b==&x=1", "?token=***&x=1")]
    [TestCase("?&&token=a&", "?&&token=***&")]
    [TestCase("?x=1#&token=a", "?x=1#&token=***")]
    public void MasksSensitiveQueryValues(string input, string expected) =>
        new SensitiveQueryMasker([]).MaskQuery(input).Should().Be(expected);

    /// <summary>A query without a sensitive value is returned as the same instance.</summary>
    /// <param name="input">The query string as received.</param>
    [TestCase("")]
    [TestCase("?")]
    [TestCase("?tokenizer=bert&my_token=1")]
    [TestCase("?token=&x=%zz+%20")]
    [TestCase("?token&apikey")]
    [TestCase("?q=token=a")]
    public void KeepsOtherQueriesAsIs(string input) =>
        new SensitiveQueryMasker([]).MaskQuery(input).Should().BeSameAs(input);

    /// <summary>Only the query part of a URL is masked, valid or not.</summary>
    /// <param name="input">The URL as received.</param>
    /// <param name="expected">The logged URL.</param>
    [TestCase("https://app.local/a?access_token=s&b=1", "https://app.local/a?access_token=***&b=1")]
    [TestCase("https://app.local/a?b=1&token=s#top", "https://app.local/a?b=1&token=***#top")]
    [TestCase("not a url?token=s", "not a url?token=***")]
    [TestCase("https://app.local/token=s", "https://app.local/token=s")]
    [TestCase("", "")]
    public void MasksSensitiveUrlValues(string input, string expected) =>
        new SensitiveQueryMasker([]).MaskUrl(input).Should().Be(expected);

    /// <summary>Every built-in name is masked, also when names are configured.</summary>
    /// <param name="name">The built-in name.</param>
    [TestCaseSource(nameof(BuiltInNames))]
    public void BuiltInNamesAreAlwaysMasked(string name) =>
        new SensitiveQueryMasker(["code"]).MaskQuery($"?{name}=s&code=s").Should().Be($"?{name}=***&code=***");

    /// <summary>Blank configured names are ignored, and surrounding spaces are trimmed.</summary>
    [Test]
    public void BlankConfiguredNamesAreIgnored() =>
        new SensitiveQueryMasker([string.Empty, " ", " code "]).MaskQuery("?=a&+=b&code=c").Should().Be("?=a&+=b&code=***");
}
