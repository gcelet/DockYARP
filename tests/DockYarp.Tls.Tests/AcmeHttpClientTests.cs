namespace DockYarp.Tls.Tests;

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using AwesomeAssertions;

using DockYarp.Tls.Acme;

/// <summary>Tests the pieces of the hand-rolled ACME wire client that don't need a live CA: replay-nonce
/// lifecycle and the bounded <c>badNonce</c> retry RFC 8555 §6.7 documents. Uses a queued fake
/// <see cref="HttpMessageHandler"/> — no external library or live server involved, mirroring
/// <c>AcmeJwsTests</c>'s own self-contained approach.</summary>
public sealed class AcmeHttpClientTests
{
    private const string DirectoryJson = """
        {"newNonce":"https://acme.example/new-nonce","newAccount":"https://acme.example/new-account","newOrder":"https://acme.example/new-order"}
        """;

    private const string DirectoryJsonWithRevoke = """
        {"newNonce":"https://acme.example/new-nonce","newAccount":"https://acme.example/new-account","newOrder":"https://acme.example/new-order","revokeCert":"https://acme.example/revoke-cert"}
        """;

    private static AcmeHttpClient NewClient(QueueHandler handler) =>
        new(new HttpClient(handler), new Uri("https://acme.example/directory"), ECDsa.Create(ECCurve.NamedCurves.nistP256));

    [Test]
    public async Task CreateOrder_FetchesNonceOnceThenReusesTheOneFromEachResponse()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => OrderCreatedResponse("""{"status":"pending","authorizations":[],"finalize":"https://acme.example/finalize/1"}""", "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        await client.CreateOrderAsync("app.local", CancellationToken.None);

        handler.Requests.Should().HaveCount(3, "directory, one nonce fetch, one signed POST");
        handler.Requests[1].Method.Should().Be(HttpMethod.Head, "the nonce endpoint is polled with HEAD");
    }

    [Test]
    public async Task SendSigned_RetriesOnceOnBadNonceThenSucceeds()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.BadRequest, """{"type":"urn:ietf:params:acme:error:badNonce","detail":"stale"}""", "nonce-B"),
            _ => OrderCreatedResponse("""{"status":"pending","authorizations":[],"finalize":"https://acme.example/finalize/1"}""", "nonce-C"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        AcmeOrderCreated created = await client.CreateOrderAsync("app.local", CancellationToken.None);

        created.OrderUrl.Should().Be("https://acme.example/order/1");
        created.Order.Status.Should().Be("pending");
        handler.Requests.Should().HaveCount(4, "directory, nonce fetch, one failed POST, one retried POST");
    }

    [Test]
    public async Task SendSigned_ThrowsImmediatelyOnANonBadNonceError()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.Forbidden, """{"type":"urn:ietf:params:acme:error:unauthorized","detail":"nope"}""", "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.CreateOrderAsync("app.local", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*nope*");
        handler.Requests.Should().HaveCount(3, "no retry for a non-badNonce error");
    }

    [Test]
    public async Task SendSigned_ThrowsAfterExhaustingTheSingleBadNonceRetry()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.BadRequest, """{"type":"urn:ietf:params:acme:error:badNonce","detail":"stale-1"}""", "nonce-B"),
            _ => JsonResponse(HttpStatusCode.BadRequest, """{"type":"urn:ietf:params:acme:error:badNonce","detail":"stale-2"}""", "nonce-C"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.CreateOrderAsync("app.local", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        handler.Requests.Should().HaveCount(4, "exactly one retry attempt, not unbounded");
    }

    [Test]
    public async Task SendSigned_RetriesOnceOnRateLimitedWithRetryAfterThenSucceeds()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => RateLimitedResponse(retryAfterSeconds: 1, "nonce-B"),
            _ => OrderCreatedResponse("""{"status":"pending","authorizations":[],"finalize":"https://acme.example/finalize/1"}""", "nonce-C"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        AcmeOrderCreated created = await client.CreateOrderAsync("app.local", CancellationToken.None);
        stopwatch.Stop();

        created.Order.Status.Should().Be("pending");
        handler.Requests.Should().HaveCount(4, "directory, nonce fetch, one rate-limited POST, one retried POST");
        stopwatch.Elapsed.Should().BeGreaterThanOrEqualTo(
            TimeSpan.FromMilliseconds(900), "the 1s Retry-After must actually be awaited, not skipped");
    }

    [Test]
    public async Task SendSigned_RateLimitedWithoutRetryAfter_ThrowsImmediately()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.TooManyRequests, """{"type":"urn:ietf:params:acme:error:rateLimited","detail":"slow down"}""", "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.CreateOrderAsync("app.local", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*slow down*");
        handler.Requests.Should().HaveCount(3, "no Retry-After to honor, so no retry — same as any other error");
    }

    [Test]
    public async Task SendSigned_NonRateLimitedErrorWithRetryAfter_ThrowsImmediately()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => RateLimitedResponse(retryAfterSeconds: 1, "nonce-B", problemType: "urn:ietf:params:acme:error:unauthorized"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.CreateOrderAsync("app.local", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
        handler.Requests.Should().HaveCount(3, "Retry-After is only honored for a rateLimited error, not others");
    }

    [Test]
    public async Task GetAuthorization_SurfacesRetryAfterFromTheResponse()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => AuthorizationResponseWithRetryAfter("""{"status":"pending","challenges":[]}""", "nonce-B", retryAfterSeconds: 5),
        ]);
        AcmeHttpClient client = NewClient(handler);

        AcmePollResult<AcmeAuthorization> result =
            await client.GetAuthorizationAsync("https://acme.example/authz/1", CancellationToken.None);

        result.Resource.Status.Should().Be("pending");
        result.RetryAfter.Should().Be(TimeSpan.FromSeconds(5));
    }

    [Test]
    public async Task GetAuthorization_WithNoRetryAfter_SurfacesNull()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.OK, """{"status":"pending","challenges":[]}""", "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        AcmePollResult<AcmeAuthorization> result =
            await client.GetAuthorizationAsync("https://acme.example/authz/1", CancellationToken.None);

        result.RetryAfter.Should().BeNull();
    }

    [Test]
    public async Task GetAuthorization_WithAnUnknownTokenlessChallenge_StillDeserializes()
    {
        // Shape of the Let's Encrypt staging authorization that broke every order: an extra challenge type
        // (dns-persist-01 draft) with no "token" next to the token-based ones.
        const string AuthorizationJson = """
            {"status":"pending","identifier":{"type":"dns","value":"app.example.com"},"challenges":[
              {"type":"http-01","url":"https://acme.example/chall/h","status":"pending","token":"tok-http"},
              {"type":"dns-01","url":"https://acme.example/chall/d","status":"pending","token":"tok-dns"},
              {"type":"dns-persist-01","url":"https://acme.example/chall/p","status":"pending","issuer-domain-names":["letsencrypt.org"]}
            ]}
            """;
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.OK, AuthorizationJson, "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        AcmePollResult<AcmeAuthorization> result =
            await client.GetAuthorizationAsync("https://acme.example/authz/1", CancellationToken.None);

        result.Resource.Challenges.Should().HaveCount(3);
        result.Resource.Challenges[2].Type.Should().Be("dns-persist-01");
        result.Resource.Challenges[2].Token.Should().BeNull();
    }

    [Test]
    public async Task RevokeCertificate_SignsAndPostsWhenTheDirectoryAdvertisesRevocation()
    {
        QueueHandler handler = new(
        [
            _ => JsonResponse(HttpStatusCode.OK, DirectoryJsonWithRevoke, nonce: null),
            _ => NonceOnly("nonce-A"),
            _ => JsonResponse(HttpStatusCode.OK, "{}", "nonce-B"),
        ]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.RevokeCertificateAsync([1, 2, 3], CancellationToken.None);

        await act.Should().NotThrowAsync();
        handler.Requests.Should().HaveCount(3, "directory, one nonce fetch, one signed POST to revokeCert");
        handler.Requests[2].RequestUri.Should().Be(new Uri("https://acme.example/revoke-cert"));
    }

    [Test]
    public async Task RevokeCertificate_ThrowsClearlyWhenTheDirectoryHasNoRevokeUrl()
    {
        QueueHandler handler = new([_ => JsonResponse(HttpStatusCode.OK, DirectoryJson, nonce: null)]);
        AcmeHttpClient client = NewClient(handler);

        Func<Task> act = async () => await client.RevokeCertificateAsync([1, 2, 3], CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*revocation*");
        handler.Requests.Should().HaveCount(1, "only the directory fetch — no signed request should be attempted");
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json, string? nonce)
    {
        HttpResponseMessage response = new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        if (nonce is not null)
        {
            response.Headers.Add("Replay-Nonce", nonce);
        }

        return response;
    }

    private static HttpResponseMessage OrderCreatedResponse(string json, string nonce)
    {
        HttpResponseMessage response = JsonResponse(HttpStatusCode.Created, json, nonce);
        response.Headers.Location = new Uri("https://acme.example/order/1");
        return response;
    }

    private static HttpResponseMessage NonceOnly(string nonce)
    {
        HttpResponseMessage response = new(HttpStatusCode.NoContent);
        response.Headers.Add("Replay-Nonce", nonce);
        return response;
    }

    private static HttpResponseMessage RateLimitedResponse(
        int retryAfterSeconds, string nonce, string problemType = "urn:ietf:params:acme:error:rateLimited")
    {
        HttpResponseMessage response = JsonResponse(
            HttpStatusCode.TooManyRequests, $$"""{"type":"{{problemType}}","detail":"slow down"}""", nonce);
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds));
        return response;
    }

    private static HttpResponseMessage AuthorizationResponseWithRetryAfter(string json, string nonce, int retryAfterSeconds)
    {
        HttpResponseMessage response = JsonResponse(HttpStatusCode.OK, json, nonce);
        response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds));
        return response;
    }

    private sealed class QueueHandler(IReadOnlyList<Func<HttpRequestMessage, HttpResponseMessage>> responses) : HttpMessageHandler
    {
        private int index;

        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(responses[index++](request));
        }
    }
}
