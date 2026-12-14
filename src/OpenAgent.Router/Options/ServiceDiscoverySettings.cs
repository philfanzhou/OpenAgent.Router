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

    private const string RefreshIntervalSecondsKey = "RefreshIntervalSeconds";
    private const string HeartbeatStaleAfterSecondsKey = "HeartbeatStaleAfterSeconds";
    private const string SnapshotMaxAgeSecondsKey = "SnapshotMaxAgeSeconds";
    private const string RedisFailureModeKey = "RedisFailureMode";
    private const int DefaultRefreshIntervalSeconds = 5;
    private const int DefaultHeartbeatStaleAfterSeconds = 60;
    private const int DefaultSnapshotMaxAgeSeconds = 15;
    private const int MinimumIntervalSeconds = 1;

    internal static ServiceDiscoverySettings FromConfiguration(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(SectionName);
        return new(
            TimeSpan.FromSeconds(Math.Max(section.GetValue(RefreshIntervalSecondsKey, DefaultRefreshIntervalSeconds), MinimumIntervalSeconds)),
            TimeSpan.FromSeconds(Math.Max(section.GetValue(HeartbeatStaleAfterSecondsKey, DefaultHeartbeatStaleAfterSeconds), MinimumIntervalSeconds)),
            TimeSpan.FromSeconds(Math.Max(section.GetValue(SnapshotMaxAgeSecondsKey, DefaultSnapshotMaxAgeSeconds), MinimumIntervalSeconds)),
            Enum.TryParse(section[RedisFailureModeKey], true, out RedisDiscoveryFailureMode mode)
                ? mode
                : RedisDiscoveryFailureMode.StaticOnly);
    }
}
