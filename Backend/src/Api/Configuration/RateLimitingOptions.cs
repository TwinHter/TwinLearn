namespace Api.Configuration;

public class RateLimitBucketOptions
{
    public int PermitLimit { get; set; }
    public int WindowSeconds { get; set; } = 60;
    public int QueueLimit { get; set; } = 0;
}

public class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";
    public const string GeneralPolicy = "GeneralApi";
    public const string LlmPolicy = "LlmApi";

    public RateLimitBucketOptions General { get; set; } = new()
    {
        PermitLimit = 60,
        WindowSeconds = 60,
        QueueLimit = 0
    };

    public RateLimitBucketOptions Llm { get; set; } = new()
    {
        PermitLimit = 10,
        WindowSeconds = 60,
        QueueLimit = 0
    };
}
