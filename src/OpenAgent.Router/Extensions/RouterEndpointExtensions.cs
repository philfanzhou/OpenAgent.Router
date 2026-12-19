using OpenAgent.Contracts.Security;
using OpenAgent.Router.Hosting;
using OpenAgent.Router.Endpoints;
using OpenAgent.Router.Models;
using Yarp.ReverseProxy.Forwarder;

namespace OpenAgent.Router;

public static class RouterEndpointExtensions
{
    private const int HttpClientTimeoutSeconds = 15;
    private const int ForwarderTimeoutSeconds = 100;

    public static IEndpointRouteBuilder MapRouterEndpoints(this IEndpointRouteBuilder app)
    {
        var httpClient = new HttpMessageInvoker(HttpClientSecurity.CreateSocketsHttpHandler(
            app.ServiceProvider.GetRequiredService<IConfiguration>(),
            TimeSpan.FromSeconds(HttpClientTimeoutSeconds)));
        var requestConfig = new ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromSeconds(ForwarderTimeoutSeconds) };

        Task<IResult> ForwardToEngine(
            HttpContext context,
            IHttpForwarder forwarder,
            IAgentUserContext userContext,
            IRouteTable routeTable,
            ILogger<Program> logger) =>
            GatewayProxyHandler.HandleAsync(
                context, forwarder, userContext, routeTable, logger, httpClient, requestConfig);

        foreach (ChatProtocol protocol in Enum.GetValues<ChatProtocol>())
        {
            app.MapPost(ChatProtocols.Path(protocol), (
                HttpContext context,
                IAgentSelectionService selectionService,
                ChatSessionTracker sessions,
                IAgentProviderRegistry providers,
                IAgentForwarder agentForwarder,
                IAgentUserContext userContext,
                ILogger<Program> logger,
                CancellationToken cancellationToken) =>
                ChatEndpointHandler.HandleAsync(
                    protocol, context, selectionService, sessions, providers, agentForwarder,
                    userContext, logger, cancellationToken))
                .WithName($"RouterChat{protocol}")
                .WithTags("Chat");
        }

        app.MapGet("/v1/models", (
            IAgentCatalogService catalog,
            IAgentUserContext userContext,
            HttpContext context,
            CancellationToken cancellationToken) =>
            ModelCatalogEndpointHandler.HandleAsync(catalog, userContext, context, cancellationToken))
            .WithName("RouterListModels")
            .WithTags("Models");
        app.MapGet("/api/v1/agent/me", ForwardToEngine)
            .WithName("RouterCurrentUser")
            .WithTags("Agent Catalog");
        // File assets are owned by Engine, but clients use the Router as their
        // single API origin. Preserve multipart request bodies and binary
        // responses by forwarding every file method through YARP.
        app.MapMethods(
            "/api/v1/agent/files/{**path}",
            [HttpMethods.Get, HttpMethods.Post],
            ForwardToEngine)
            .WithName("RouterFiles")
            .WithTags("Files");
        IHostEnvironment environment = app.ServiceProvider.GetRequiredService<IHostEnvironment>();
        if (environment.IsDevelopment())
        {
            // The management proxy is only available in Development.
            app.MapMethods(
                "/api/v1/admin/{**path}",
                [HttpMethods.Get, HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete, HttpMethods.Patch],
                ForwardToEngine)
                .WithName("RouterAdminProxy")
                .WithTags("Admin");
        }
        return app;
    }
}
