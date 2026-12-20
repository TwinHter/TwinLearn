using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Application.Constants;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Configuration;

public static class ApiRateLimitingConfiguration
{
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var options = new RateLimitingOptions();
        configuration.GetSection(RateLimitingOptions.SectionName).Bind(options);

        return services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(RateLimitingOptions.GeneralPolicy, context => CreatePartition(context, options.General));
            limiter.AddPolicy(RateLimitingOptions.LlmPolicy, context => CreatePartition(context, options.Llm));

            limiter.OnRejected = async (context, cancellationToken) =>
            {
                var httpContext = context.HttpContext;
                var policy = httpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
                var isLlm = policy == RateLimitingOptions.LlmPolicy;
                var bucket = isLlm ? options.Llm : options.General;
                var retryAfterSeconds = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter)
                    ? Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds))
                    : Math.Max(1, bucket.WindowSeconds);

                httpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
                await httpContext.Response.WriteAsJsonAsync(new
                {
                    code = isLlm ? ErrorCodes.RateLimitLlmExceeded : ErrorCodes.RateLimitExceeded,
                    message = isLlm ? "Too many AI requests. Please wait before trying again." : "Too many requests. Please try again later.",
                    retryAfterSeconds,
                    traceId = httpContext.TraceIdentifier
                }, cancellationToken);
            };
        });
    }

    private static RateLimitPartition<string> CreatePartition(HttpContext context, RateLimitBucketOptions bucket)
    {
        return RateLimitPartition.GetFixedWindowLimiter(GetPartitionKey(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, bucket.PermitLimit),
            Window = TimeSpan.FromSeconds(Math.Max(1, bucket.WindowSeconds)),
            QueueLimit = Math.Max(0, bucket.QueueLimit),
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            AutoReplenishment = true
        });
    }

    private static string GetPartitionKey(HttpContext context)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (context.User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(userId))
        {
            return $"user:{userId}";
        }

        var clientIp = context.Connection.RemoteIpAddress;
        if (clientIp?.IsIPv4MappedToIPv6 == true)
        {
            clientIp = clientIp.MapToIPv4();
        }

        return $"ip:{clientIp?.ToString() ?? "unknown"}";
    }
}
