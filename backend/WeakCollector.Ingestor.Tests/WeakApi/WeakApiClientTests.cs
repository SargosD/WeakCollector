using System.Net;
using WeakCollector.Ingestor.Tests.Support;
using static WeakCollector.Ingestor.Tests.Support.WeakApiServer;

namespace WeakCollector.Ingestor.Tests.WeakApi;

public class WeakApiClientTests : IClassFixture<WeakApiServer>
{
    private readonly WeakApiServer _api;

    public WeakApiClientTests(WeakApiServer api)
    {
        _api = api;
        _api.Reset();
    }

    [Fact]
    public async Task Retries_server_errors_until_success()
    {
        _api.RespondInOrder(
            Status(HttpStatusCode.InternalServerError),
            Status(HttpStatusCode.BadGateway),
            Ok(SampleMeters.ThreeTypes));

        var meters = await IngestorServices.Client(_api.Url).GetMetersAsync(CancellationToken.None);

        _api.Calls.ShouldBe(3);
        meters.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Retries_rate_limit_until_success()
    {
        _api.RespondInOrder(Status(HttpStatusCode.TooManyRequests), Ok(SampleMeters.ThreeTypes));

        var meters = await IngestorServices.Client(_api.Url).GetMetersAsync(CancellationToken.None);

        _api.Calls.ShouldBe(2);
        meters.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Gives_up_after_configured_retries()
    {
        _api.RespondInOrder(
            Status(HttpStatusCode.InternalServerError),
            Status(HttpStatusCode.InternalServerError),
            Status(HttpStatusCode.InternalServerError),
            Status(HttpStatusCode.GatewayTimeout));

        var exception = await Should.ThrowAsync<HttpRequestException>(
            () => IngestorServices.Client(_api.Url).GetMetersAsync(CancellationToken.None));

        _api.Calls.ShouldBe(4);
        exception.StatusCode.ShouldBe(HttpStatusCode.GatewayTimeout);
    }

    [Fact]
    public async Task Sends_api_key_header()
    {
        _api.Respond(Ok(SampleMeters.ThreeTypes), apiKey: "test-key");

        var meters = await IngestorServices.Client(_api.Url).GetMetersAsync(CancellationToken.None);

        meters.Count.ShouldBe(3);
    }
}
