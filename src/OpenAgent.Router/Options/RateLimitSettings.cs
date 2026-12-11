namespace OpenAgent.Router.Options;

internal enum RateLimitFailureMode
{
    Local,
    FailOpen,
    FailClosed
}

internal sealed record RateLimitSettings(
    double RequestsPerSecond,
    double BurstCapacity,
    RateLimitFailureMode FailureMode)
{
    internal const string SectionName = "RouterSettings:RateLimiting";

    private const double DefaultRequestsPerSecond = 100d;
    private const double MinimumRequestsPerSecond = 0.001d;
    private const double DefaultBurstCapacity = 200d;
    private const double MinimumBurstCapacity = 1d;

    internal static RateLimitSettings FromConfiguration(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(SectionName);
        return new(
            Math.Max(section.GetValue("RequestsPerSecond", DefaultRequestsPerSecond), MinimumRequestsPerSecond),
            Math.Max(section.GetValue("BurstCapacity", DefaultBurstCapacity), MinimumBurstCapacity),
            Enum.TryParse(section["FailureMode"], true, out RateLimitFailureMode mode)
                ? mode
                : RateLimitFailureMode.Local);
    }
}
