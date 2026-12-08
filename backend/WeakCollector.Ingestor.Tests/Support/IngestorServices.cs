using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using WeakCollector.Ingestor.Polling;
using WeakCollector.Ingestor.WeakApi;

namespace WeakCollector.Ingestor.Tests.Support;

internal static class IngestorServices
{
    public static ServiceProvider Build(string baseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["WeakApi:BaseUrl"] = baseUrl,
                ["WeakApi:ApiKey"] = "test-key",
                ["WeakApi:RetryCount"] = "3",
                ["WeakApi:RetryDelayMilliseconds"] = "1",
                ["WeakApi:AttemptTimeoutSeconds"] = "5",
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddMassTransitTestHarness();
        services.AddSingleton<IngestRunner>();
        services.AddWeakApiClient(configuration);

        return services.BuildServiceProvider();
    }

    public static async Task<ServiceProvider> StartAsync(string baseUrl)
    {
        var provider = Build(baseUrl);
        await provider.GetRequiredService<ITestHarness>().Start();
        return provider;
    }

    public static WeakApiClient Client(string baseUrl) =>
        Build(baseUrl).GetRequiredService<WeakApiClient>();
}
