using OpenAgent.Router.Observability;
using StackExchange.Redis;

namespace OpenAgent.Router.Security;

internal sealed class AgentConfigAccessor(
    IConnectionMultiplexer? redis,
    ILogger<AgentVisibilityService> logger)
{
    // Key scheme mirrors ChatSessionTracker: a constant prefix plus the entity identifier.
    private const string ConfigKeyPrefix = "agent:config:";
    private const string PublishedIndexKey = "agent:published:index";

    internal async Task<List<string>> GetPublishedAgentIdsAsync(CancellationToken cancellationToken)
    {
        if (redis == null)
        {
            return [];
        }

        try
        {
            var members = await redis.GetDatabase().SetMembersAsync(PublishedIndexKey);
            return members.Select(member => member.ToString()).ToList();
        }
        catch (Exception exception)
        {
            RouterLog.GetPublishedAgentIdsFailed(logger, exception);
            return [];
        }
    }

    internal async Task<string?> GetAgentConfigAsync(string agentId, CancellationToken cancellationToken)
    {
        if (redis == null)
        {
            return null;
        }

        try
        {
            var value = await redis.GetDatabase().StringGetAsync(ConfigKeyPrefix + agentId);
            return value.HasValue ? value.ToString() : null;
        }
        catch (Exception exception)
        {
            RouterLog.GetAgentConfigFailed(logger, exception, agentId);
            return null;
        }
    }
}
