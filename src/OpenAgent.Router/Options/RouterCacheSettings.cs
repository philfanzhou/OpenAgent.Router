namespace OpenAgent.Router.Options;

internal sealed class RouterCacheSettings
{
    private const int DefaultMaxRequestBodyBytes = 1024 * 1024;
    private const int DefaultMaxResponseBodyBytes = 4 * 1024 * 1024;
    private const int MinBodyBytes = 1024;
    private const int MaxRequestBodyBytesLimit = 16 * 1024 * 1024;
    private const int MaxResponseBodyBytesLimit = 32 * 1024 * 1024;
    private const int DefaultIdempotencyTtlSeconds = 86400;
    private const int MinIdempotencyTtlSeconds = 60;
    private const int MaxIdempotencyTtlSeconds = 7 * 24 * 60 * 60;
    private const int DefaultIdempotencyPendingTtlSeconds = 120;
    private const int MinIdempotencyPendingTtlSeconds = 5;
    private const int MaxIdempotencyPendingTtlSeconds = 15 * 60;
    private const int DefaultQueryTtlSeconds = 300;
    private const int MinQueryTtlSeconds = 1;
    private const int MaxQueryTtlSeconds = 24 * 60 * 60;

    internal RouterCacheSettings(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection("RouterSettings:Caching");
        MaxRequestBodyBytes = Math.Clamp(
            section.GetValue("MaxRequestBodyBytes", DefaultMaxRequestBodyBytes),
            MinBodyBytes,
            MaxRequestBodyBytesLimit);
        MaxResponseBodyBytes = Math.Clamp(
            section.GetValue("MaxResponseBodyBytes", DefaultMaxResponseBodyBytes),
            MinBodyBytes,
            MaxResponseBodyBytesLimit);
        IdempotencyTimeToLive = TimeSpan.FromSeconds(Math.Clamp(
            section.GetValue("IdempotencyTtlSeconds", DefaultIdempotencyTtlSeconds),
            MinIdempotencyTtlSeconds,
            MaxIdempotencyTtlSeconds));
        IdempotencyPendingTimeToLive = TimeSpan.FromSeconds(Math.Clamp(
            section.GetValue("IdempotencyPendingTtlSeconds", DefaultIdempotencyPendingTtlSeconds),
            MinIdempotencyPendingTtlSeconds,
            MaxIdempotencyPendingTtlSeconds));
        QueryTimeToLive = TimeSpan.FromSeconds(Math.Clamp(
            section.GetValue("QueryTtlSeconds", DefaultQueryTtlSeconds),
            MinQueryTtlSeconds,
            MaxQueryTtlSeconds));
    }

    internal int MaxRequestBodyBytes { get; }

    internal int MaxResponseBodyBytes { get; }

    internal TimeSpan IdempotencyTimeToLive { get; }

    internal TimeSpan IdempotencyPendingTimeToLive { get; }

    internal TimeSpan QueryTimeToLive { get; }
}
