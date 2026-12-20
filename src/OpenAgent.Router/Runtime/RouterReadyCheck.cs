using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenAgent.Router.Models;
using OpenAgent.Router.Observability;
using StackExchange.Redis;

namespace OpenAgent.Router;

internal sealed class RouterReadyCheck : IHealthCheck
{
    private const int MaxProbeAttempts = 2;
    private const string ReadyState = "Ready";
    private const string UnavailableState = "Unavailable";
    private const string EngineCheckKey = "engine";
    private const string RedisCheckKey = "redis";
    private const string ChatIntent = "chat";
    private const string ReadyDescription = "Router is ready";
    private const string NoDownstreamDescription = "Router has no serviceable downstream";

    private readonly IConnectionMultiplexer? _redis;
    private readonly IRouteTable _routeTable;
    private readonly IEngineReadinessProbe _probe;
    private readonly IEndpointHealthTracker _healthTracker;
    private readonly ILogger<RouterReadyCheck> _logger;
    private readonly IAgentProviderRegistry? _providers;
    private readonly IHostEnvironment? _environment;
    private readonly DecisionModelStatus? _decisionModel;

    public RouterReadyCheck(
        IRouteTable routeTable,
        IEngineReadinessProbe probe,
        IEndpointHealthTracker healthTracker,
        ILogger<RouterReadyCheck> logger,
        IConnectionMultiplexer? redis = null,
        IAgentProviderRegistry? providers = null,
        IHostEnvironment? environment = null,
        DecisionModelStatus? decisionModel = null)
    {
        _redis = redis;
        _routeTable = routeTable;
        _probe = probe;
        _healthTracker = healthTracker;
        _logger = logger;
        _providers = providers;
        _environment = environment;
        _decisionModel = decisionModel;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        Dictionary<string, object> checks = [];
        bool redisDegraded = await CheckRedisAsync(checks, cancellationToken)
            .ConfigureAwait(false);
        if (redisDegraded && _environment is { } environment && !environment.IsDevelopment())
            return HealthCheckResult.Unhealthy("Router conversation storage is unavailable", data: checks);
        if (_providers != null)
        {
            return await CheckProvidersAsync(checks, redisDegraded, cancellationToken)
                .ConfigureAwait(false);
        }
        string? endpoint = _routeTable.GetTargetEndpoint(ChatIntent);
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            checks[EngineCheckKey] = "No Engine endpoint is available";
            return HealthCheckResult.Unhealthy(NoDownstreamDescription, data: checks);
        }

        if (await _probe.IsReadyAsync(endpoint, cancellationToken).ConfigureAwait(false))
        {
            _healthTracker.ReportSuccess(endpoint);
            checks[EngineCheckKey] = $"Engine is ready: {endpoint}";
            return redisDegraded
                ? HealthCheckResult.Degraded("Router is serving through a degraded discovery path", data: checks)
                : HealthCheckResult.Healthy(ReadyDescription, data: checks);
        }

        _healthTracker.ReportFailure(endpoint);
        RouterLog.DownstreamQuarantined(_logger, endpoint);
        string? fallbackEndpoint = _routeTable.GetTargetEndpoint(ChatIntent);
        if (!string.IsNullOrWhiteSpace(fallbackEndpoint) &&
            !string.Equals(endpoint, fallbackEndpoint, StringComparison.OrdinalIgnoreCase) &&
            await _probe.IsReadyAsync(fallbackEndpoint, cancellationToken).ConfigureAwait(false))
        {
            _healthTracker.ReportSuccess(fallbackEndpoint);
            RouterLog.ReadinessFallbackSelected(_logger, endpoint, fallbackEndpoint);
            checks[EngineCheckKey] = $"Fallback Engine is ready: {fallbackEndpoint}";
            return HealthCheckResult.Degraded(
                "Router is serving through a fallback downstream", data: checks);
        }

        checks[EngineCheckKey] = $"Engine is unreachable: {endpoint}";
        return HealthCheckResult.Unhealthy("Router downstream is not serviceable", data: checks);
    }

    private async Task<HealthCheckResult> CheckProvidersAsync(
        Dictionary<string, object> checks,
        bool redisDegraded,
        CancellationToken cancellationToken)
    {
        bool anyReady = false;
        foreach (IAgentProvider provider in _providers!.Providers)
        {
            for (int attempt = 0; attempt < MaxProbeAttempts; attempt++)
            {
                var target = await provider.ResolveForwardingAsync(ChatProtocol.ChatCompletions, null, null, cancellationToken)
                    .ConfigureAwait(false);
                if (target == null) break;
                if (_healthTracker.IsChatQuarantined(target.DestinationPrefix))
                {
                    checks[provider.Id] = UnavailableState;
                    break;
                }
                if (await _probe.IsReadyAsync(target.DestinationPrefix, cancellationToken).ConfigureAwait(false))
                {
                    _healthTracker.ReportSuccess(target.DestinationPrefix);
                    anyReady = true;
                    checks[provider.Id] = ReadyState;
                    break;
                }
                _healthTracker.ReportFailure(target.DestinationPrefix);
                checks[provider.Id] = UnavailableState;
            }
        }
        return !anyReady ? HealthCheckResult.Unhealthy(NoDownstreamDescription, data: checks)
            : redisDegraded || checks.Values.Contains(UnavailableState) || _decisionModel?.IsDegraded == true
                ? HealthCheckResult.Degraded("Router is serving through a degraded dependency path", data: checks)
                : HealthCheckResult.Healthy(ReadyDescription, data: checks);
    }

    private async Task<bool> CheckRedisAsync(
        IDictionary<string, object> checks,
        CancellationToken cancellationToken)
    {
        if (_redis == null)
        {
            checks[RedisCheckKey] = "Redis is not configured; static discovery is active";
            return false;
        }

        try
        {
            await _redis.GetDatabase().PingAsync()
                .WaitAsync(cancellationToken).ConfigureAwait(false);
            checks[RedisCheckKey] = "Redis connection is healthy";
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RouterLog.RedisPingFailedDuringReadinessCheck(_logger, ex);
            checks[RedisCheckKey] = "Redis connection is degraded";
            return true;
        }
    }
}
