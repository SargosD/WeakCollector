using System.Net;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using WeakCollector.Ingestor.Polling;
using WeakCollector.Ingestor.Tests.Support;
using WeakCollector.Messaging.Messages;
using static WeakCollector.Ingestor.Tests.Support.WeakApiServer;

namespace WeakCollector.Ingestor.Tests.Polling;

public class IngestRunnerTests : IClassFixture<WeakApiServer>
{
    private readonly WeakApiServer _api;

    public IngestRunnerTests(WeakApiServer api)
    {
        _api = api;
        _api.Reset();
    }

    [Fact]
    public async Task Publishes_polled_meters()
    {
        _api.Respond(Ok(SampleMeters.ThreeTypes));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(1);
        PublishedPolls(services).ShouldHaveSingleItem().Context.Message.Meters.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Publishes_polled_meters_after_retries()
    {
        _api.RespondInOrder(
            Status(HttpStatusCode.InternalServerError),
            Status(HttpStatusCode.TooManyRequests),
            Ok(SampleMeters.ThreeTypes));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(3);
        PublishedPolls(services).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Publishes_nothing_when_rate_limit_persists()
    {
        _api.Respond(Status(HttpStatusCode.TooManyRequests));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(4);
        PublishedPolls(services).ShouldBeEmpty();
    }

    [Fact]
    public async Task Publishes_nothing_when_retries_are_exhausted()
    {
        _api.Respond(Status(HttpStatusCode.InternalServerError));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(4);
        PublishedPolls(services).ShouldBeEmpty();
    }

    [Fact]
    public async Task Publishes_unknown_meter_types_as_received()
    {
        _api.Respond(Ok(SampleMeters.WithUnknownType));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(1);
        PublishedPolls(services).ShouldHaveSingleItem().Context.Message.Meters.Select(meter => meter.Type).ShouldBe(["energy", "water"]);
    }

    [Theory]
    [InlineData(SampleMeters.Corrupted)]
    [InlineData(SampleMeters.MissingPayload)]
    [InlineData(SampleMeters.NullName)]
    [InlineData("[]")]
    public async Task Publishes_nothing_when_response_is_invalid(string body)
    {
        _api.Respond(Ok(body));
        await using var services = await IngestorServices.StartAsync(_api.Url);

        await services.GetRequiredService<IngestRunner>().RunAsync(CancellationToken.None);

        _api.Calls.ShouldBe(1);
        PublishedPolls(services).ShouldBeEmpty();
    }

    private static List<IPublishedMessage<MetersPolled>> PublishedPolls(IServiceProvider services) =>
        services.GetRequiredService<ITestHarness>().Published.Select<MetersPolled>().ToList();
}
