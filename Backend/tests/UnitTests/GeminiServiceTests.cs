using System.Net;
using System.Text;
using Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace UnitTests;

public class GeminiServiceTests
{
    private static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ExternalServices:AiUrl"] = "http://127.0.0.1:8000/api/ai"
            })
            .Build();

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }

    [Fact]
    public async Task CheckSyntaxAsync_ReturnsFailure_WhenUpstreamReturns503()
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable))));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.CheckSyntaxAsync("int main() { return 0; }");

        Assert.False(result.IsSuccess);
        Assert.Contains("ServiceUnavailable", result.ErrorMessage);
    }

    [Fact]
    public async Task TaskSolverAsync_ReturnsFailure_WhenHttpRequestExceptionThrown()
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new HttpRequestException("Connection refused"))));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.TaskSolverAsync("Solve two sum");

        Assert.False(result.IsSuccess);
        Assert.Contains("AI upstream unavailable", result.ErrorMessage);
        Assert.Contains("Connection refused", result.ErrorMessage);
    }

    [Fact]
    public async Task CheckSyntaxAsync_ReturnsFailure_WhenRequestTimesOut()
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("Request timed out"))));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.CheckSyntaxAsync("print(1)");

        Assert.False(result.IsSuccess);
        Assert.Contains("AI upstream unavailable", result.ErrorMessage);
    }

    [Fact]
    public async Task CheckSyntaxAsync_ReturnsFailure_WhenPayloadContainsError()
    {
        var json = """{"result":"","processing_time_ms":12.5,"error":"Upstream model quota exceeded","ai_model":"gemini-2.0-flash"}""";
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.CheckSyntaxAsync("print(1)");

        Assert.False(result.IsSuccess);
        Assert.Equal("Upstream model quota exceeded", result.ErrorMessage);
    }

    [Fact]
    public async Task TaskSolverAsync_ReturnsFailure_WhenResultIsEmpty()
    {
        var json = """{"result":"   ","processing_time_ms":8.0,"error":null,"ai_model":"gemini-2.0-flash"}""";
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.TaskSolverAsync("Solve problem");

        Assert.False(result.IsSuccess);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task TaskSolverAsync_ReturnsSuccess_WhenUpstreamReturnsValidPayload()
    {
        var json = """{"result":"Use a hash map.","processing_time_ms":42.5,"error":null,"ai_model":"gemini-2.0-flash"}""";
        var httpClient = new HttpClient(new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            })));
        var service = new GeminiService_v2(httpClient, BuildConfiguration());

        var result = await service.TaskSolverAsync("Solve two sum");

        Assert.True(result.IsSuccess);
        Assert.Null(result.ErrorMessage);
        Assert.Equal("Use a hash map.", result.ResponseText);
        Assert.Equal("gemini-2.0-flash", result.ModelVersionUsed);
        Assert.Equal(42.5, result.ProcessingTimeMs);
    }
}
