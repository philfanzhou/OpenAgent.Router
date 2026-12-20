using System.Text.Json;
using OpenAgent.Contracts.Configuration;
using OpenAgent.Router.Models;

namespace OpenAgent.Router.Routing;

internal sealed class AgentCatalogService(
    IAgentProviderRegistry providers,
    IEnumerable<IAgentAccessControl> accessControls) : IAgentCatalogService
{
    private const int MaxAgentIdLength = 256;
    private readonly IReadOnlyList<IAgentAccessControl> _accessControls = accessControls.ToArray();

    public Task<IReadOnlyList<AgentCatalogEntry>> GetAuthorizedAsync(
        AgentProviderRequestContext requestContext,
        CancellationToken cancellationToken) => GetAuthorizedAsync(requestContext, cancellationToken, null);

    private async Task<IReadOnlyList<AgentCatalogEntry>> GetAuthorizedAsync(
        AgentProviderRequestContext requestContext,
        CancellationToken cancellationToken,
        string? providerId)
    {
        List<AgentCatalogEntry> entries = [];
        bool hasAvailableProvider = false;
        foreach (IAgentProvider provider in providers.Providers)
        {
            if (providerId != null && !string.Equals(providerId, provider.Id, StringComparison.OrdinalIgnoreCase)) continue;
            if (requestContext.Protocol is { } protocol && !provider.Supports(protocol)) continue;
            AgentProviderCatalog? catalog = await GetCatalogAsync(
                provider,
                requestContext,
                cancellationToken).ConfigureAwait(false);
            if (catalog == null)
            {
                continue;
            }

            hasAvailableProvider = true;

            IReadOnlyList<AgentSummary> authorized = await FilterAuthorizedAgentsAsync(
                catalog,
                requestContext,
                cancellationToken).ConfigureAwait(false);

            entries.AddRange(authorized.Select(agent => new AgentCatalogEntry(
                agent,
                provider.Id)));
        }

        if (!hasAvailableProvider)
        {
            throw ProviderUnavailable();
        }

        string? conflict = entries
            .GroupBy(entry => entry.Agent.AgentId, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1)
            ?.Key;
        if (conflict != null)
        {
            throw new AgentRoutingException(
                StatusCodes.Status409Conflict,
                RouterErrorCodes.AgentIdConflict,
                $"Agent ID '{conflict}' is not unique");
        }

        return entries
            .OrderBy(entry => entry.Agent.AgentId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static async Task<AgentProviderCatalog?> GetCatalogAsync(
        IAgentProvider provider,
        AgentProviderRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        AgentProviderCatalog catalog;
        try
        {
            catalog = await provider.GetAgentsAsync(
                requestContext,
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException)
        {
            // A failed provider must not hide agents published by healthy providers.
            return null;
        }

        return catalog.IsAvailable ? catalog : null;
    }

    private async Task<IReadOnlyList<AgentSummary>> FilterAuthorizedAgentsAsync(
        AgentProviderCatalog catalog,
        AgentProviderRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<AgentSummary> authorized = catalog.Agents
            .Where(agent => !string.IsNullOrWhiteSpace(agent.AgentId)
                && agent.AgentId.Length <= MaxAgentIdLength && !agent.AgentId.Any(char.IsControl))
            .ToArray();
        foreach (IAgentAccessControl accessControl in _accessControls)
        {
            authorized = await accessControl.GetAuthorizedAgentsAsync(
                requestContext.UserContext,
                authorized,
                cancellationToken).ConfigureAwait(false);
        }

        return authorized;
    }

    public async Task<AgentCatalogEntry> ResolveAsync(
        AgentProviderRequestContext requestContext,
        string agentId,
        CancellationToken cancellationToken,
        string? providerId = null)
    {
        IReadOnlyList<AgentCatalogEntry> entries = await GetAuthorizedAsync(
            requestContext,
            cancellationToken, providerId).ConfigureAwait(false);
        AgentCatalogEntry? entry = entries.FirstOrDefault(candidate =>
            string.Equals(
                candidate.Agent.AgentId,
                agentId,
                StringComparison.OrdinalIgnoreCase));
        return entry ?? throw new AgentRoutingException(
            StatusCodes.Status404NotFound,
            RouterErrorCodes.AgentNotFound,
            "Agent was not found");
    }

    private static AgentRoutingException ProviderUnavailable() => new(
        StatusCodes.Status503ServiceUnavailable,
        RouterErrorCodes.AgentProviderUnavailable,
        "Agent catalog is temporarily unavailable");
}
