using System.Security.Claims;
using OpenAgent.Contracts.Requests;
using OpenAgent.Contracts.Security;
using OpenAgent.Router.Hosting.Security;
using OpenAgent.Router.Observability;

namespace OpenAgent.Router.Security;

public class JwtUserContextMiddleware
{
    internal const string UserContextItemKey = "AgentUserContext";

    private const string SubjectClaimType = "sub";
    private const string PreferredUsernameClaimType = "preferred_username";
    private const string UsernameClaimType = "username";
    private const string EmailClaimType = "email";
    private const string RolesClaimType = "roles";
    private const string GroupsClaimType = "groups";
    private const string GroupClaimType = "group";
    private const string AudienceClaimType = "aud";

    private const string TenantRequiredPathPrefix = "/v1";
    private const string AgentApiPathPrefix = "/api/v1/agent";
    private const string AdminApiPathPrefix = "/api/v1/admin";

    private readonly RequestDelegate _next;
    private readonly ILogger<JwtUserContextMiddleware> _logger;
    public JwtUserContextMiddleware(
        RequestDelegate next,
        ILogger<JwtUserContextMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        IAgentUserContext userContext;

        if (context.User?.Identity?.IsAuthenticated == true)
        {
            var userId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.User.FindFirst(SubjectClaimType)?.Value
                ?? "unknown";
            string? username = context.User.FindFirst(PreferredUsernameClaimType)?.Value
                ?? context.User.FindFirst(UsernameClaimType)?.Value
                ?? context.User.Identity?.Name;
            string? email = context.User.FindFirst(EmailClaimType)?.Value
                ?? context.User.FindFirst(ClaimTypes.Email)?.Value;

            string? tenantId = TenantIdentityResolver.ResolveClaimsOnly(context.User);

            if (RequiresTenant(context.Request.Path)
                && string.IsNullOrWhiteSpace(tenantId))
            {
                // 交给共享的全局异常处理中间件，输出统一 ProblemDetails（含 traceId）。
                throw new AgentException(
                    AgentErrorCode.TenantNotFound,
                    "A tenant identifier is required for this request.");
            }

            var roles = context.User.Claims
                .Where(c => c.Type == ClaimTypes.Role || c.Type == RolesClaimType)
                .Select(c => c.Value)
                .ToList();

            var groups = context.User.Claims
                .Where(c => c.Type == GroupsClaimType || c.Type == GroupClaimType)
                .Select(c => c.Value)
                .ToList();

            var claims = context.User.Claims
                .GroupBy(c => c.Type)
                .ToDictionary(g => g.Key, g => string.Join(",", g.Select(c => c.Value)));

            var audience = context.User.Claims
                .Where(c => c.Type == AudienceClaimType)
                .Select(c => c.Value)
                .ToList();

            userContext = new AgentUserContext
            {
                UserId = userId,
                Username = username,
                Email = email,
                TenantId = tenantId,
                Groups = groups,
                Roles = roles,
                Claims = claims,
                Audience = audience,
                IsAuthenticated = true
            };

            RouterLog.AuthenticatedUserContextCreated(_logger, userId, tenantId, roles.Count, groups.Count, audience.Count);
        }
        else
        {
            userContext = new AgentUserContext
            {
                UserId = "anonymous",
                TenantId = null,
                Groups = new List<string>(),
                Roles = new List<string>(),
                Claims = new Dictionary<string, string>(),
                Audience = new List<string> { "router" },
                IsAuthenticated = false
            };
        }

        context.Items[UserContextItemKey] = userContext;

        await _next(context);
    }

    private static bool RequiresTenant(PathString path) =>
        path.StartsWithSegments(TenantRequiredPathPrefix)
        || path.StartsWithSegments(AgentApiPathPrefix)
        || path.StartsWithSegments(AdminApiPathPrefix);
}
