using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Api.Configuration;
using Application.Constants;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace UnitTests;

public class ApiRateLimitingTests
{
    private static ServiceProvider BuildServices(string? trustedProxy = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["RateLimiting:General:PermitLimit"] = "1",
            ["RateLimiting:Llm:PermitLimit"] = "1"
        };
        if (trustedProxy != null)
        {
            values["ForwardedHeaders:KnownProxies:0"] = trustedProxy;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMetrics();
        services.AddTrustedForwardedHeaders(configuration);
        services.AddApiRateLimiting(configuration);
        return services.BuildServiceProvider();
    }

    private static RequestDelegate BuildPipeline(IServiceProvider services)
    {
        var app = new ApplicationBuilder(services);
        app.UseForwardedHeaders();
        app.UseRateLimiter();
        app.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return Task.CompletedTask;
        });
        return app.Build();
    }

    private static DefaultHttpContext CreateContext(IServiceProvider services, string ip, string policy,
        string? forwardedFor = null, string? userId = null, bool exempt = false)
    {
        var context = new DefaultHttpContext { RequestServices = services };
        context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        context.Response.Body = new MemoryStream();
        if (forwardedFor != null)
        {
            context.Request.Headers["X-Forwarded-For"] = forwardedFor;
        }
        if (userId != null)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"));
        }

        var metadata = new List<object> { new EnableRateLimitingAttribute(policy) };
        if (exempt) metadata.Add(new DisableRateLimitingAttribute());
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(metadata), "test"));
        return context;
    }

    [Fact]
    public async Task DirectRequests_CannotBypassRateLimitWithForwardedFor()
    {
        await using var services = BuildServices();
        var pipeline = BuildPipeline(services);
        var first = CreateContext(services, "127.0.0.1", RateLimitingOptions.GeneralPolicy, "198.51.100.1");
        var second = CreateContext(services, "127.0.0.1", RateLimitingOptions.GeneralPolicy, "198.51.100.2");

        await pipeline(first);
        await pipeline(second);

        Assert.Equal(StatusCodes.Status204NoContent, first.Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, second.Response.StatusCode);
        using var body = JsonDocument.Parse(((MemoryStream)second.Response.Body).ToArray());
        Assert.Equal(ErrorCodes.RateLimitExceeded, body.RootElement.GetProperty("code").GetString());
        Assert.InRange(body.RootElement.GetProperty("retryAfterSeconds").GetInt32(), 1, 60);
        Assert.Equal(body.RootElement.GetProperty("retryAfterSeconds").GetInt32().ToString(), second.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task TrustedProxy_UsesIndividualClientPartitions_UnknownProxyCannotSpoof()
    {
        await using var services = BuildServices("10.0.0.10");
        var pipeline = BuildPipeline(services);
        var first = CreateContext(services, "10.0.0.10", RateLimitingOptions.GeneralPolicy, "198.51.100.1");
        var other = CreateContext(services, "10.0.0.10", RateLimitingOptions.GeneralPolicy, "198.51.100.2");
        var repeated = CreateContext(services, "10.0.0.10", RateLimitingOptions.GeneralPolicy, "198.51.100.1");
        var untrusted = CreateContext(services, "10.0.0.11", RateLimitingOptions.GeneralPolicy, "198.51.100.1");
        var spoofed = CreateContext(services, "10.0.0.11", RateLimitingOptions.GeneralPolicy, "198.51.100.3");

        foreach (var context in new[] { first, other, repeated, untrusted, spoofed }) await pipeline(context);

        Assert.Equal(StatusCodes.Status204NoContent, first.Response.StatusCode);
        Assert.Equal(StatusCodes.Status204NoContent, other.Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, repeated.Response.StatusCode);
        Assert.Equal(StatusCodes.Status204NoContent, untrusted.Response.StatusCode);
        Assert.Equal(StatusCodes.Status429TooManyRequests, spoofed.Response.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedLlmQuota_IsPerUser_SeparateFromGeneralAndExemptEndpoints()
    {
        await using var services = BuildServices();
        var pipeline = BuildPipeline(services);
        var first = CreateContext(services, "198.51.100.1", RateLimitingOptions.LlmPolicy, userId: "1");
        var repeated = CreateContext(services, "198.51.100.2", RateLimitingOptions.LlmPolicy, userId: "1");
        var otherUser = CreateContext(services, "198.51.100.1", RateLimitingOptions.LlmPolicy, userId: "2");
        var general = CreateContext(services, "198.51.100.1", RateLimitingOptions.GeneralPolicy, userId: "1");
        var exempt = CreateContext(services, "198.51.100.1", RateLimitingOptions.GeneralPolicy, userId: "1", exempt: true);

        foreach (var context in new[] { first, repeated, otherUser, general, exempt }) await pipeline(context);

        Assert.Equal(StatusCodes.Status429TooManyRequests, repeated.Response.StatusCode);
        using var body = JsonDocument.Parse(((MemoryStream)repeated.Response.Body).ToArray());
        Assert.Equal(ErrorCodes.RateLimitLlmExceeded, body.RootElement.GetProperty("code").GetString());
        Assert.Equal(StatusCodes.Status204NoContent, otherUser.Response.StatusCode);
        Assert.Equal(StatusCodes.Status204NoContent, general.Response.StatusCode);
        Assert.Equal(StatusCodes.Status204NoContent, exempt.Response.StatusCode);
    }
}
