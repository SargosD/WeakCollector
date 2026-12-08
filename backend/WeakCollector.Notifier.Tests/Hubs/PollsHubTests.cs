using MassTransit;
using MassTransit.Testing;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using WeakCollector.Messaging.Messages;
using WeakCollector.Notifier.Hubs;

namespace WeakCollector.Notifier.Tests.Hubs;

public class PollsHubTests
{
    [Fact]
    public async Task Connected_clients_receive_stored_polls()
    {
        await using var factory = new WebApplicationFactory<Program>();
        var app = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddMassTransitTestHarness()));

        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(app.Server.BaseAddress, "hubs/polls"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => app.Server.CreateHandler();
            })
            .Build();
        var received = new TaskCompletionSource<PollStored>();
        connection.On<PollStored>(nameof(IPollsClient.PollStored), received.SetResult);
        await connection.StartAsync(TestContext.Current.CancellationToken);

        var poll = new PollStored(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero),
            [new StoredReading(1, "Kitchen", "energy", [new StoredMeasurement(1, "energy", "418.67", "NUMBER")])]);

        await app.Services.GetRequiredService<ITestHarness>().Bus.Publish(poll, TestContext.Current.CancellationToken);

        var sent = await received.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        sent.PollId.ShouldBe(poll.PollId);
        sent.PolledAt.ShouldBe(poll.PolledAt);
        var reading = sent.Readings.ShouldHaveSingleItem();
        (reading.Id, reading.Location, reading.Type).ShouldBe((1L, "Kitchen", "energy"));
        reading.Measurements.ShouldHaveSingleItem().ShouldBe(new StoredMeasurement(1, "energy", "418.67", "NUMBER"));
    }
}
