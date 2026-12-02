using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using NSubstitute;

namespace WorkshopUpload.Tests;

[TestClass]
public sealed class SteamWebApiTests
{
    private const string ItemId = "3145348939";

    private StubHandler _handler = null!;
    private HttpClient _http = null!;

    private HttpMethod? _method;
    private Uri? _uri;
    private string? _form;

    [TestInitialize]
    public void CreateClient()
    {
        _handler = Substitute.For<StubHandler>();
        _http = new HttpClient(_handler);
    }

    [TestCleanup]
    public void DisposeClient() => _http.Dispose();

    [TestMethod]
    public async Task RequestPostsTheItemToGetPublishedFileDetails()
    {
        Respond(HttpStatusCode.OK, """{ "response": { "publishedfiledetails": [ { "result": 1, "time_updated": 1764633600, "description": "text" } ] } }""");

        _ = await SteamWebApi.GetDetailsAsync(_http, ItemId);

        _ = await _handler.Received(1).Send(Arg.Any<HttpRequestMessage>());
        _method.Should().Be(HttpMethod.Post);
        _uri.Should().Be(new Uri("https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/"));
        Uri.UnescapeDataString(_form!).Should().Be($"itemcount=1&publishedfileids[0]={ItemId}");
    }

    [TestMethod]
    public async Task WellFormedBodyReturnsUpdateTimeAndDescription()
    {
        Respond(HttpStatusCode.OK, """{ "response": { "publishedfiledetails": [ { "result": 1, "time_updated": 1764633600, "description": "Natural Lighting" } ] } }""");

        var details = await SteamWebApi.GetDetailsAsync(_http, ItemId);

        details.Should().Be(new WorkshopItemDetails(1_764_633_600, "Natural Lighting"));
    }

    [TestMethod]
    public async Task NullDescriptionReturnsEmptyString()
    {
        Respond(HttpStatusCode.OK, """{ "response": { "publishedfiledetails": [ { "result": 1, "time_updated": 1764633600, "description": null } ] } }""");

        var details = await SteamWebApi.GetDetailsAsync(_http, ItemId);

        details.Description.Should().BeEmpty();
    }

    [TestMethod]
    public async Task FailedStatusThrowsHttpRequestException()
    {
        Respond(HttpStatusCode.InternalServerError, "{}");

        await FluentActions.Awaiting(() => SteamWebApi.GetDetailsAsync(_http, ItemId)).Should().ThrowAsync<HttpRequestException>();
    }

    [TestMethod]
    public async Task NonJsonBodyThrowsJsonException()
    {
        Respond(HttpStatusCode.OK, "<html><body>Steam is down for maintenance</body></html>");

        await FluentActions.Awaiting(() => SteamWebApi.GetDetailsAsync(_http, ItemId)).Should().ThrowAsync<JsonException>();
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("""{ "response": {} }""")]
    [DataRow("""{ "response": { "publishedfiledetails": {} } }""")]
    [DataRow("""{ "response": { "publishedfiledetails": [] } }""")]
    public async Task BodyWithoutDetailsIsRefused(string body)
    {
        Respond(HttpStatusCode.OK, body);

        await Refusal.ShouldRefuseAsync(
            () => SteamWebApi.GetDetailsAsync(_http, ItemId),
            $"the Steam Web API returned no details for item {ItemId}");
    }

    [TestMethod]
    [DataRow("""{ "time_updated": 1764633600, "description": "text" }""")]
    [DataRow("""{ "result": 9, "time_updated": 1764633600, "description": "text" }""")]
    [DataRow("""{ "result": 1, "description": "text" }""")]
    [DataRow("""{ "result": 1, "time_updated": 1764633600 }""")]
    public async Task UnreadableItemIsRefused(string item)
    {
        Respond(HttpStatusCode.OK, $$"""{ "response": { "publishedfiledetails": [ {{item}} ] } }""");

        await Refusal.ShouldRefuseAsync(
            () => SteamWebApi.GetDetailsAsync(_http, ItemId),
            $"the Steam Web API reports item {ItemId} as unreadable");
    }

    [TestMethod]
    [DataRow("""{ "result": "1", "time_updated": 1764633600, "description": "text" }""")]
    [DataRow("""{ "result": 1, "time_updated": "1764633600", "description": "text" }""")]
    [DataRow("""{ "result": 1, "time_updated": 1764633600, "description": 42 }""")]
    public async Task ValueOfTheWrongKindThrowsInvalidOperationException(string item)
    {
        Respond(HttpStatusCode.OK, $$"""{ "response": { "publishedfiledetails": [ {{item}} ] } }""");

        await FluentActions.Awaiting(() => SteamWebApi.GetDetailsAsync(_http, ItemId)).Should().ThrowAsync<InvalidOperationException>();
    }

    private void Respond(HttpStatusCode status, string body) =>
        _handler.Send(Arg.Any<HttpRequestMessage>()).Returns(async call =>
        {
            // GetDetailsAsync disposes the form when it returns, so the request is read here.
            var request = call.Arg<HttpRequestMessage>();
            _method = request.Method;
            _uri = request.RequestUri;
            _form = await request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        });
}
