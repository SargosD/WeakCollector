using System.Text.Json;
using MassTransit;
using Polly.CircuitBreaker;
using Polly.Timeout;
using WeakCollector.Ingestor.Models;
using WeakCollector.Ingestor.WeakApi;
using WeakCollector.Messaging.Messages;

namespace WeakCollector.Ingestor.Polling;

internal sealed class IngestRunner(
    WeakApiClient client,
    IBus bus,
    TimeProvider timeProvider,
    ILogger<IngestRunner> logger)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            var meters = await client.GetMetersAsync(cancellationToken);
            var polledAt = timeProvider.GetUtcNow();
            if (meters.Count == 0)
            {
                logger.LogWarning("Poll returned no meters");
                return;
            }

            var message = new MetersPolled(
                Guid.NewGuid(),
                polledAt,
                [.. meters.Select(meter => new Meter(meter.Type, meter.Name, meter.Payload))]);

            await bus.Publish(message, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Poll failed with status {StatusCode}: {Error}", (int?)ex.StatusCode, ex.Message);
        }
        catch (JsonException ex)
        {
            logger.LogWarning("Poll returned invalid data: {Error}", ex.Message);
        }
        catch (BrokenCircuitException)
        {
            logger.LogWarning("Poll skipped because the circuit is open");
        }
        catch (Exception ex) when (ex is TimeoutRejectedException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Poll timed out");
        }
    }
}
