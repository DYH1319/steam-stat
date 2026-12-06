using System.Net;
using System.Text;
using FluentAssertions;
using NUnit.Framework;
using SteamStat.Core.Server;
using SteamStat.Core.Sync;

namespace SteamStat.Core.Tests.Server;

[TestFixture]
public sealed class ServerClientTests
{
    [TestCase("https://steam-stat.example.com", "https://steam-stat.example.com/")]
    [TestCase(" https://example.com/stat ", "https://example.com/stat/")]
    [TestCase("http://localhost:8787", "http://localhost:8787/")]
    [TestCase("http://192.168.1.20:8787", "http://192.168.1.20:8787/")]
    [TestCase("http://10.0.0.5", "http://10.0.0.5/")]
    [TestCase("http://nas.local:8787", "http://nas.local:8787/")]
    [TestCase("http://[::1]:8787", "http://[::1]:8787/")]
    public void NormalizeBaseUri_AcceptsHttpsAndPrivateHttp(string input, string expected)
        => ServerProtocol.NormalizeBaseUri(input)!.ToString().Should().Be(expected);

    [TestCase("http://steam-stat.example.com")]
    [TestCase("http://8.8.8.8")]
    [TestCase("ftp://example.com")]
    [TestCase("https://user:pass@example.com")]
    [TestCase("https://example.com/?token=x")]
    [TestCase("https://example.com/#x")]
    [TestCase("example.com")]
    [TestCase("")]
    [TestCase(null)]
    public void NormalizeBaseUri_RejectsPublicHttpAndCredentials(string? input)
        => ServerProtocol.NormalizeBaseUri(input).Should().BeNull();

    [Test]
    public void Endpoints_KeepTheBasePath()
    {
        var client = new SteamStatServerClient(new HttpClient(), new Uri("https://example.com/stat"), "ssd_x");
        client.Endpoint("status").ToString().Should().Be("https://example.com/stat/api/v1/status");
        client.WebSocketEndpoint().ToString().Should().Be("wss://example.com/stat/api/v1/ws");
        new SteamStatServerClient(new HttpClient(), new Uri("http://localhost:8787"), null).WebSocketEndpoint().ToString()
            .Should().Be("ws://localhost:8787/api/v1/ws");
    }

    [Test]
    public async Task Health_RejectsOtherProductsAndProtocols()
    {
        var other = Client(_ => Json("""{"product":"something-else","protocol":1}"""));
        (await other.Invoking(client => client.GetHealthAsync()).Should().ThrowAsync<ServerApiException>())
            .Which.Kind.Should().Be(ServerApiErrorKind.Incompatible);

        var newer = Client(_ => Json("""{"product":"steam-stat-server","protocol":99}"""));
        (await newer.Invoking(client => client.GetHealthAsync()).Should().ThrowAsync<ServerApiException>())
            .Which.Kind.Should().Be(ServerApiErrorKind.Incompatible);

        var ok = Client(_ => Json("""{"product":"steam-stat-server","protocol":1,"version":"6.0.0","serverId":"srv_1"}"""));
        (await ok.GetHealthAsync()).ServerId.Should().Be("srv_1");
    }

    [Test]
    public async Task Requests_SendTheTokenOnlyInTheHeader()
    {
        HttpRequestMessage? seen = null;
        var client = Client(request =>
        {
            seen = request;
            return Json("""{"code":"ABCD2345","expiresAt":10}""");
        }, token: "ssd_secret");
        (await client.CreatePairingCodeAsync()).Code.Should().Be("ABCD2345");
        seen!.Headers.Authorization!.ToString().Should().Be("Bearer ssd_secret");
        seen.RequestUri!.Query.Should().NotContain("ssd_secret");

        var unpaired = Client(_ => Json("{}"), token: null);
        (await unpaired.Invoking(item => item.GetStatusAsync()).Should().ThrowAsync<ServerApiException>())
            .Which.Kind.Should().Be(ServerApiErrorKind.Unauthorized);
    }

    [TestCase(HttpStatusCode.Unauthorized, ServerApiErrorKind.Unauthorized)]
    [TestCase(HttpStatusCode.Conflict, ServerApiErrorKind.Rejected)]
    [TestCase(HttpStatusCode.TooManyRequests, ServerApiErrorKind.Rejected)]
    [TestCase(HttpStatusCode.UpgradeRequired, ServerApiErrorKind.Incompatible)]
    [TestCase(HttpStatusCode.BadGateway, ServerApiErrorKind.Network)]
    public async Task Errors_AreClassifiedWithTheServerCode(HttpStatusCode status, ServerApiErrorKind kind)
    {
        var client = Client(_ => new HttpResponseMessage(status) { Content = new StringContent("""{"error":"alreadyInProgress"}""", Encoding.UTF8, "application/json") });
        var error = (await client.Invoking(item => item.StartLoginAsync(new ServerLoginStartRequest())).Should().ThrowAsync<ServerApiException>()).Which;
        error.Kind.Should().Be(kind);
        error.Code.Should().Be("alreadyInProgress");
    }

    [Test]
    public void ErrorBody_OnlyKeepsShortCodes()
    {
        ServerErrorBody.Code("""{"error":"invalidCode"}""").Should().Be("invalidCode");
        ServerErrorBody.Code("""{"error":"<script>alert(1)</script>"}""").Should().Be("error");
        ServerErrorBody.Code("not json").Should().Be("error");
        ServerErrorBody.Code($$"""{"error":"{{new string('a', 65)}}"}""").Should().Be("error");
    }

    [Test]
    public async Task SyncStorage_EscapesKeysAndMapsErrors()
    {
        var requests = new List<string>();
        var storage = new ServerSyncStorage(Client(request =>
        {
            requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            return request.Method == HttpMethod.Get
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error":"notFound"}""") }
                : new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("""{"error":"notYourObject"}""") };
        }));

        (await storage.GetAsync("devices/abc/seg-000000000001.ssec")).Should().BeNull();
        requests.Should().Equal("GET /api/v1/sync/objects/devices/abc/seg-000000000001.ssec");

        (await storage.Invoking(item => item.PutAsync("devices/other/info.ssec", new byte[] { 1 })).Should().ThrowAsync<SyncStorageException>())
            .Which.Kind.Should().Be(SyncStorageErrorKind.Unauthorized);
        await storage.Invoking(item => item.GetAsync("../server-auth.json")).Should().ThrowAsync<ArgumentException>();
    }

    [Test]
    public async Task Unreachable_IsANetworkError()
    {
        var client = Client(_ => throw new HttpRequestException("refused"));
        (await client.Invoking(item => item.GetStatusAsync()).Should().ThrowAsync<ServerApiException>())
            .Which.Kind.Should().Be(ServerApiErrorKind.Network);
    }

    private static SteamStatServerClient Client(Func<HttpRequestMessage, HttpResponseMessage> respond, string? token = "ssd_test")
        => new(new HttpClient(new StubHandler(respond)), new Uri("https://server.example"), token);

    private static HttpResponseMessage Json(string body)
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
