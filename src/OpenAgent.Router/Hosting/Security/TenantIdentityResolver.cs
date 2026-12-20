using System.Security.Claims;
using OpenAgent.Contracts.Requests;
using OpenAgent.Contracts.Security;

namespace OpenAgent.Router.Hosting.Security;

public static class TenantIdentityResolver
{
    public static string? ResolveClaimsOnly(ClaimsPrincipal principal)
    {
        string[] distinct = principal.Claims
            .Where(claim => claim.Type is "tenant_id" or "tid")
            .Select(claim => claim.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (distinct.Length > 1)
        {
            throw new AgentException(AgentErrorCode.TenantMismatch,
                "Authenticated identity contains conflicting tenant claims.");
        }

        return distinct.SingleOrDefault();
    }
}
