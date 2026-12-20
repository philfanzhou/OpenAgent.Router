using OpenAgent.Contracts.Requests;
using OpenAgent.Contracts.Security;
using OpenAgent.Router.Hosting.Errors;
using OpenAgent.Router.Observability;
using Yarp.ReverseProxy.Forwarder;

namespace OpenAgent.Router.Endpoints;

internal static class ForwardingErrorHandler
{
    /// <summary>
    /// Standard SDKs only understand the downstream's own error shape, so a failure that happens
    /// after the response has started leaves the stream untouched. Otherwise use the endpoint error format.
    /// </summary>
    internal static Task WriteChatErrorAsync(
        HttpContext context,
        string action,
        ForwarderError error,
        string targetEndpoint,
        string targetUrl,
        IAgentUserContext userContext,
        string? tenantId,
        string traceId,
        ILogger logger)
    {
        var exception = context.GetForwarderErrorFeature()?.Exception;
        RouterLog.ForwardingFailed(
            logger, exception, error, context.Request.Path, targetEndpoint,
            targetUrl, userContext.UserId, tenantId, traceId);
        RouterMeter.RecordForwardingFailure(action, error.ToString());
        if (context.Response.HasStarted)
        {
            return Task.CompletedTask;
        }

        bool timedOut = error == ForwarderError.RequestTimedOut;
        string problemType = timedOut ? "gateway-timeout" : "service-unavailable";
        string problemTitle = timedOut ? "GatewayTimeout" : "ServiceUnavailable";
        int problemStatus = timedOut
            ? StatusCodes.Status504GatewayTimeout
            : StatusCodes.Status503ServiceUnavailable;
        string problemDetail = timedOut
            ? "The request to the agent timed out. Please try again later."
            : "The agent is temporarily unavailable.";
        return RouterProblem.WriteAsync(context, AgentProblemDetails.Create(
            $"{AgentProblemDetails.TypePrefix}/{problemType}",
            problemTitle,
            problemStatus,
            problemDetail,
            context.Request.Path,
            traceId,
            ("errorCode", (int)AgentErrorCode.DependencyUnavailable)), context.RequestAborted);
    }
}
