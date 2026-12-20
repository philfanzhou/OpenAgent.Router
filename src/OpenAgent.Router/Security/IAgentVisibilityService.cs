using OpenAgent.Contracts.Security;

namespace OpenAgent.Router;

internal interface IAgentVisibilityService
{
    Task<bool> IsAgentVisibleToUserAsync(string agentId, IAgentUserContext userContext, CancellationToken cancellationToken = default);
}
