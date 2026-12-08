using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using WeakCollector.Ingestor.Configuration;

namespace WeakCollector.Ingestor.WeakApi;

internal static class WeakApiServiceCollectionExtensions
{
    public static IHttpClientBuilder AddWeakApiClient(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<WeakApiOptions>()
            .Bind(configuration.GetSection(WeakApiOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var httpClientBuilder = services.AddHttpClient<WeakApiClient>((provider, client) =>
        {
            var options = provider.GetRequiredService<IOptions<WeakApiOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            client.DefaultRequestHeaders.Add("X-Api-Key", options.ApiKey);
        });

        httpClientBuilder.AddStandardResilienceHandler()
            .Configure((resilience, provider) =>
            {
                var options = provider.GetRequiredService<IOptions<WeakApiOptions>>().Value;
                resilience.Retry.MaxRetryAttempts = options.RetryCount;
                resilience.Retry.Delay = TimeSpan.FromMilliseconds(options.RetryDelayMilliseconds);
                resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(options.AttemptTimeoutSeconds);
                resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(options.TotalTimeoutSeconds);
            });

        return httpClientBuilder;
    }
}
