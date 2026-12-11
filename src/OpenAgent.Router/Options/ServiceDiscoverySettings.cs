namespace OpenAgent.Router.Options;

internal enum RedisDiscoveryFailureMode
{
    StaticOnly,
    LastKnown
}

internal sealed record ServiceDiscoverySettings(
    TimeSpan RefreshInterval,
    TimeSpan HeartbeatStaleAfter,
    TimeSpan SnapshotMaxAge,
    RedisDiscoveryFailureMode RedisFailureMode)
{
    internal const string SectionName = "RouterSettings:ServiceDiscovery";

    private const int DefaultRefreshIntervalSeconds = 5;
    private const int DefaultHeartbeatStaleAfterSeconds = 60;
    private const int DefaultSnapshotMaxAgeSeconds = 15;
    private const int MinimumIntervalSeconds = 1;

    internal static ServiceDiscoverySettings FromConfiguration(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(SectionName);
        return new(
            TimeSpan.FromSeconds(Math.Max(section.GetValue("RefreshIntervalSeconds", DefaultRefreshIntervalSeconds), MinimumIntervalSeconds)),
            TimeSpan.FromSeconds(Math.Max(section.GetValue("HeartbeatStaleAfterSeconds", DefaultHeartbeatStaleAfterSeconds), MinimumIntervalSeconds)),
            TimeSpan.FromSeconds(Math.Max(section.GetValue("SnapshotMaxAgeSeconds", DefaultSnapshotMaxAgeSeconds), MinimumIntervalSeconds)),
            Enum.TryParse(section["RedisFailureMode"], true, out RedisDiscoveryFailureMode mode)
                ? mode
                : RedisDiscoveryFailureMode.StaticOnly);
    }
}
