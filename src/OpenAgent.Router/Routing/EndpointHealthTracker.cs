using System.Collections.Concurrent;

namespace OpenAgent.Router.Routing;

internal sealed class EndpointHealthTracker : IEndpointHealthTracker
{
    private const string FailureThresholdConfigPath = "RouterSettings:ServiceDiscovery:FailureThreshold";
    private const string FailureQuarantineConfigPath = "RouterSettings:ServiceDiscovery:FailureQuarantineSeconds";
    private const int DefaultFailureThreshold = 1;
    private const int MinFailureThreshold = 1;
    private const int DefaultFailureQuarantineSeconds = 30;
    private const int MinFailureQuarantineSeconds = 1;

    private readonly ConcurrentDictionary<string, FailureState> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HttpFailureState> _httpFailures = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _httpLock = new();
    private readonly int _failureThreshold;
    private readonly TimeSpan _quarantineDuration;
    private readonly TimeProvider _timeProvider;

    public EndpointHealthTracker(IConfiguration configuration)
        : this(
            Math.Max(
                configuration.GetValue(FailureThresholdConfigPath, DefaultFailureThreshold),
                MinFailureThreshold),
            TimeSpan.FromSeconds(Math.Max(
                configuration.GetValue(FailureQuarantineConfigPath, DefaultFailureQuarantineSeconds),
                MinFailureQuarantineSeconds)),
            TimeProvider.System)
    {
    }

    internal EndpointHealthTracker(
        int failureThreshold,
        TimeSpan quarantineDuration,
        TimeProvider timeProvider)
    {
        _failureThreshold = failureThreshold;
        _quarantineDuration = quarantineDuration;
        _timeProvider = timeProvider;
    }

    public bool IsChatQuarantined(string endpoint)
    {
        lock (_httpLock)
        {
            return _httpFailures.TryGetValue(endpoint, out var http) && http.ProbeAfter.HasValue;
        }
    }

    public bool IsAvailable(string endpoint)
    {
        if (IsChatQuarantined(endpoint)) return false;
        if (!_failures.TryGetValue(endpoint, out FailureState? state))
        {
            return true;
        }

        if (state.Failures < _failureThreshold)
        {
            return true;
        }

        if (state.QuarantinedUntil <= _timeProvider.GetUtcNow())
        {
            _failures.TryRemove(endpoint, out _);
            return true;
        }

        return false;
    }

    // Only completed chat responses affect the consecutive-503 count. A readiness
    // poll of a healthy sibling or an unrelated gateway request cannot reset it.
    public bool ReportChatResponse(string endpoint, int statusCode)
    {
        lock (_httpLock)
        {
            _httpFailures.TryGetValue(endpoint, out var previous);
            if (previous?.ProbeAfter != null) return false;
            // A complete HTTP exchange ends the transport failure streak even for a 503.
            ReportSuccess(endpoint);
            if (statusCode != StatusCodes.Status503ServiceUnavailable)
            {
                _httpFailures.Remove(endpoint);
                return false;
            }

            int count = (previous?.Count ?? 0) + 1;
            bool quarantine = count >= Math.Max(2, _failureThreshold);
            _httpFailures[endpoint] = new(count, quarantine ? _timeProvider.GetUtcNow() + _quarantineDuration : null);
            return quarantine;
        }
    }

    internal async Task ProbeDueEndpointsAsync(IEngineReadinessProbe probe, CancellationToken cancellationToken)
    {
        string[] due;
        lock (_httpLock)
        {
            DateTimeOffset now = _timeProvider.GetUtcNow();
            due = _httpFailures.Where(entry => entry.Value.ProbeAfter <= now)
                .Select(entry => entry.Key).ToArray();
        }
        foreach (string endpoint in due)
        {
            bool ready = await probe.IsReadyAsync(endpoint, cancellationToken).ConfigureAwait(false);
            lock (_httpLock)
            {
                if (ready)
                {
                    _httpFailures.Remove(endpoint);
                    ReportSuccess(endpoint);
                }
                else
                {
                    var state = _httpFailures[endpoint];
                    _httpFailures[endpoint] = state with { ProbeAfter = _timeProvider.GetUtcNow() + _quarantineDuration };
                }
            }
        }
    }

    private sealed record HttpFailureState(int Count, DateTimeOffset? ProbeAfter);

    public void ReportSuccess(string endpoint)
    {
        _failures.TryRemove(endpoint, out _);
    }

    public void ReportFailure(string endpoint)
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        _failures.AddOrUpdate(
            endpoint,
            _ => new FailureState(1, now + _quarantineDuration),
            (_, current) => new FailureState(current.Failures + 1, now + _quarantineDuration));
    }

    private sealed record FailureState(int Failures, DateTimeOffset QuarantinedUntil);
}
