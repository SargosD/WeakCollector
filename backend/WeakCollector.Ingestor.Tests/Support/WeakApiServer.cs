using System.Net;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace WeakCollector.Ingestor.Tests.Support;

public sealed class WeakApiServer : IDisposable
{
    private readonly WireMockServer _server = WireMockServer.Start();

    public string Url => _server.Url!;

    public int Calls => _server.LogEntries.Count;

    public static IResponseBuilder Status(HttpStatusCode status) =>
        Response.Create().WithStatusCode(status);

    public static IResponseBuilder Ok(string body) =>
        Response.Create().WithStatusCode(HttpStatusCode.OK).WithHeader("Content-Type", "application/json").WithBody(body);

    public void Respond(IResponseBuilder response, string? apiKey = null)
    {
        var request = Request.Create().WithPath("/meters").UsingGet();
        if (apiKey is not null)
        {
            request = request.WithHeader("X-Api-Key", apiKey);
        }

        _server.Given(request).RespondWith(response);
    }

    public void RespondInOrder(params IResponseBuilder[] responses)
    {
        for (var i = 0; i < responses.Length; i++)
        {
            var mapping = _server.Given(Request.Create().WithPath("/meters").UsingGet()).InScenario("meters");
            if (i > 0)
            {
                mapping = mapping.WhenStateIs($"{i}");
            }

            if (i < responses.Length - 1)
            {
                mapping = mapping.WillSetStateTo($"{i + 1}");
            }

            mapping.RespondWith(responses[i]);
        }
    }

    public void Reset()
    {
        _server.Reset();
        _server.ResetScenarios();
    }

    public void Dispose() => _server.Stop();
}
