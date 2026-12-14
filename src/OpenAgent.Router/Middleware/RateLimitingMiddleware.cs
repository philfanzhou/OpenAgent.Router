using System.Diagnostics;
using OpenAgent.Contracts.Security;
using OpenAgent.Router.Endpoints;
using OpenAgent.Router.Hosting.Errors;
using OpenAgent.Router.Observability;

namespace OpenAgent.Router.Middleware;

internal sealed class RateLimitingMiddleware(RequestDelegate next, ILogger<RateLimitingMiddleware> logger)
{
    private const int MinRetryAfterSeconds = 1;

    public async Task InvokeAsync(
        HttpContext context,
        IAgentUserContext userContext,
        IRateLimiter rateLimiter)
    {
        if (!userContext.IsAuthenticated)
        {
            await next(context);
            return;
        }

        var tenantId = userContext.TenantId;
        var clientId = $"{tenantId}:{userContext.UserId}";
        RateLimitDecision decision = await rateLimiter.AcquireAsync(
            clientId, context.RequestAborted).ConfigureAwait(false);
        if (!decision.IsAllowed)
        {
            RouterLog.RateLimited(
                logger, RouterRequestMetadata.GetAction(context), clientId,
                userContext.UserId, tenantId, Activity.Current?.Id ?? context.TraceIdentifier);
            int retryAfterSeconds = Math.Max((int)Math.Ceiling(decision.RetryAfter.TotalSeconds), MinRetryAfterSeconds);
            context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            await RouterProblem.WriteAsync(
                context,
                AgentProblemDetails.RateLimited(
                    $"Too many requests. Retry after {retryAfterSeconds} seconds.", context),
                context.RequestAborted).ConfigureAwait(false);
            return;
        }

        await next(context);
    }
}
