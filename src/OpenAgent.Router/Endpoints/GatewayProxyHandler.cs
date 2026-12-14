using System.Diagnostics;
using OpenAgent.Contracts.Requests;
using OpenAgent.Contracts.Security;
using OpenAgent.Router.Hosting.Errors;
using OpenAgent.Router.Observability;
using OpenAgent.Router.Middleware;
using Yarp.ReverseProxy.Forwarder;

namespace OpenAgent.Router.Endpoints;

internal static class GatewayProxyHandler
{
    internal static async Task<IResult> HandleAsync(
        HttpContext context,
        IHttpForwarder forwarder,
        IAgentUserContext userContext,
        IRouteTable routeTable,
        ILogger logger,
        HttpMessageInvoker httpClient,
        ForwarderRequestConfig requestConfig,
        bool requireAuthentication)
    {
        if (requireAuthentication && !userContext.IsAuthenticated)
        {
            return TypedResults.Problem(AgentProblemDetails.AuthenticationRequired(
                "Authentication is required.", context));
        }

        string? tenantId = userContext.IsAuthenticated
            ? userContext.TenantId
            : null;
        string? conversationId = userContext.IsAuthenticated
            ? context.Request.Headers[RouterCachePolicy.ConversationHeader].FirstOrDefault()
            : null;
        string? targetEndpoint = routeTable.GetTargetEndpoint("chat", tenantId, conversationId);
        if (string.IsNullOrWhiteSpace(targetEndpoint))
        {
            return ServiceUnavailableProblem(
                context,
                "no-engine-available",
                "NoEngineAvailable",
                "No Engine is available to serve this request.");
        }

        string targetUrl = $"{targetEndpoint.TrimEnd('/')}{context.Request.Path}{context.Request.QueryString}";
        string traceId = Activity.Current?.Id ?? context.TraceIdentifier;
        ForwarderError error;
        try
        {
            error = await forwarder.SendAsync(
                context,
                targetEndpoint,
                httpClient,
                requestConfig,
                (_, proxyRequest) => ForwardingContextBuilder.ApplyAsync(
                    proxyRequest,
                    new Uri(targetUrl),
                    traceId)).ConfigureAwait(false);
        }
        catch
        {
            RouterMeter.RecordForward("other", succeeded: false);
            throw;
        }
        RouterMeter.RecordForward("other", error == ForwarderError.None);
        if (error == ForwarderError.None)
        {
            context.RequestServices.GetService<IEndpointHealthTracker>()?.ReportSuccess(targetEndpoint);
            return Results.Empty;
        }

        context.RequestServices.GetService<IEndpointHealthTracker>()?.ReportFailure(targetEndpoint);
        RouterLog.DownstreamQuarantined(logger, targetEndpoint);

        RouterLog.ForwardingFailed(
            logger,
            context.GetForwarderErrorFeature()?.Exception,
            error,
            context.Request.Path,
            targetEndpoint,
            targetUrl,
            userContext.UserId,
            tenantId,
            traceId);
        RouterMeter.RecordForwardingFailure("other", error.ToString());
        return ServiceUnavailableProblem(
            context,
            "forwarding-failed",
            "ForwardingFailed",
            $"Forwarding to the Engine failed ({error}).");
    }

    private static IResult ServiceUnavailableProblem(
        HttpContext context,
        string errorType,
        string title,
        string detail) =>
        TypedResults.Problem(AgentProblemDetails.Create(
            $"{AgentProblemDetails.TypePrefix}/{errorType}",
            title,
            StatusCodes.Status503ServiceUnavailable,
            detail,
            context.Request.Path,
            AgentProblemDetails.ResolveTraceId(context),
            ("errorCode", (int)AgentErrorCode.DependencyUnavailable)));

}
