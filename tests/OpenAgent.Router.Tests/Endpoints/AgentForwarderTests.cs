using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using OpenAgent.Contracts.Configuration;
using OpenAgent.Contracts.Security;
using OpenAgent.Router.Endpoints;
using OpenAgent.Router.Models;
using Xunit;
using Yarp.ReverseProxy.Forwarder;

namespace OpenAgent.Router.Tests.Endpoints;

public class AgentForwarderTests
{
    [Fact]
    public async Task ForwardAsync_ProviderUnavailable_PassesRoutingValuesAndReturnsUnavailable()
    {
        var provider = new RecordingProvider();
        using ServiceProvider services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IAgentUserContext>(new AgentUserContext
            {
                UserId = "user-1",
                TenantId = "user-tenant",
                IsAuthenticated = true
            })
            .BuildServiceProvider();
        var context = new DefaultHttpContext
        {
            RequestServices = services
        };
        using var forwarder = new AgentForwarder(
            null!,
            NullLogger<AgentForwarder>.Instance,
            new StubEndpointHealthTracker(),
            new ConfigurationBuilder().Build());

        await forwarder.ForwardAsync(
            context,
            provider,
            ChatProtocol.ChatCompletions,
            true,
            "session-1",
            CancellationToken.None);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        Assert.Equal(ChatProtocol.ChatCompletions, provider.Protocol);
        Assert.Equal("user-tenant", provider.TenantId);
        Assert.Equal("session-1", provider.SessionId);
    }

    [Fact]
    public async Task ForwardAsync_ClientAbortedSse_DoesNotReportDownstreamFailure()
    {
        // 用户停止生成时客户端断开 SSE，YARP 返回取消类错误（如 ResponseBodyCanceled）：
        // 这是正常结束，计为下游故障会把 Engine 隔离 30 秒（FailureThreshold=1）。
        using var aborted = new CancellationTokenSource();
        aborted.Cancel();
        var provider = new RecordingProvider
        {
            Target = new AgentForwardingTarget(
                "http://localhost:5208",
                new Uri("http://localhost:5208/v1/chat/completions"))
        };
        using ServiceProvider services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IAgentUserContext>(new AgentUserContext
            {
                UserId = "user-1",
                TenantId = "user-tenant",
                IsAuthenticated = true
            })
            .BuildServiceProvider();
        var context = new DefaultHttpContext
        {
            RequestServices = services
        };
        context.RequestAborted = aborted.Token;
        var healthTracker = new RecordingEndpointHealthTracker();
        using var forwarder = new AgentForwarder(
            new FixedResultForwarder(ForwarderError.ResponseBodyCanceled),
            NullLogger<AgentForwarder>.Instance,
            healthTracker,
            new ConfigurationBuilder().Build());

        await forwarder.ForwardAsync(
            context,
            provider,
            ChatProtocol.ChatCompletions,
            true,
            "session-1",
            CancellationToken.None);

        Assert.Empty(healthTracker.Failures);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Theory]
    [InlineData(ForwarderError.RequestTimedOut, StatusCodes.Status504GatewayTimeout)]
    [InlineData(ForwarderError.Request, StatusCodes.Status503ServiceUnavailable)]
    public async Task ForwardAsync_TransportFailure_PreservesSdkErrorAndTrace(
        ForwarderError error, int expectedStatus)
    {
        RecordingProvider provider = new()
        {
            Target = new AgentForwardingTarget(
                "http://localhost:5208", new Uri("http://localhost:5208/v1/chat/completions"))
        };
        using ServiceProvider services = new ServiceCollection()
            .AddSingleton<IAgentUserContext>(new AgentUserContext { UserId = "user-1", IsAuthenticated = true })
            .BuildServiceProvider();
        DefaultHttpContext context = new() { RequestServices = services, TraceIdentifier = "trace-1" };
        context.Request.Path = "/v1/chat/completions";
        context.Response.Body = new MemoryStream();
        RecordingEndpointHealthTracker health = new();
        using AgentForwarder forwarder = new(
            new FixedResultForwarder(error), NullLogger<AgentForwarder>.Instance,
            health, new ConfigurationBuilder().Build());

        await forwarder.ForwardAsync(
            context, provider, ChatProtocol.ChatCompletions, true, "session-1", CancellationToken.None);

        Assert.Equal(expectedStatus, context.Response.StatusCode);
        Assert.Equal("http://localhost:5208", Assert.Single(health.Failures));
        context.Response.Body.Position = 0;
        using JsonDocument body = await JsonDocument.ParseAsync(context.Response.Body);
        JsonElement failure = body.RootElement.GetProperty("error");
        Assert.Equal("server_error", failure.GetProperty("type").GetString());
        Assert.Equal(System.Diagnostics.Activity.Current?.Id ?? "trace-1", failure.GetProperty("trace_id").GetString());
    }

    private sealed class FixedResultForwarder(ForwarderError result) : IHttpForwarder
    {
        public ValueTask<ForwarderError> SendAsync(
            HttpContext context,
            string destinationPrefix,
            HttpMessageInvoker httpClient,
            ForwarderRequestConfig requestConfig,
            [AllowNull] HttpTransformer transformer) => ValueTask.FromResult(result);
    }

    private sealed class RecordingProvider : IAgentProvider
    {
        public string Id => "partner";
        public bool Supports(ChatProtocol protocol) => true;
        public ChatProtocol? Protocol { get; private set; }
        public string? TenantId { get; private set; }
        public string? SessionId { get; private set; }
        public AgentForwardingTarget? Target { get; set; }

        public Task<AgentProviderCatalog> GetAgentsAsync(
            AgentProviderRequestContext requestContext,
            CancellationToken cancellationToken) =>
            Task.FromResult(new AgentProviderCatalog([]));

        public Task<AgentForwardingTarget?> ResolveForwardingAsync(
            ChatProtocol protocol,
            string? tenantId,
            string? sessionId,
            CancellationToken cancellationToken)
        {
            Protocol = protocol;
            TenantId = tenantId;
            SessionId = sessionId;
            return Task.FromResult(Target);
        }

        public ValueTask ConfigureRequestAsync(
            HttpRequestMessage request,
            AgentForwardingTarget target,
            CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }

    private sealed class StubEndpointHealthTracker : IEndpointHealthTracker
    {
        public bool IsAvailable(string endpoint) => true;
        public bool IsChatQuarantined(string endpoint) => false;
        public bool ReportChatResponse(string endpoint, int statusCode) => false;
        public void ReportSuccess(string endpoint) { }
        public void ReportFailure(string endpoint) { }
    }

    private sealed class RecordingEndpointHealthTracker : IEndpointHealthTracker
    {
        public List<string> Failures { get; } = [];

        public bool IsAvailable(string endpoint) => true;
        public bool IsChatQuarantined(string endpoint) => false;
        public bool ReportChatResponse(string endpoint, int statusCode) => false;
        public void ReportSuccess(string endpoint) { }
        public void ReportFailure(string endpoint) => Failures.Add(endpoint);
    }
}
