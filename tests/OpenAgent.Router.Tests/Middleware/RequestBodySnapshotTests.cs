using Microsoft.AspNetCore.Http;
using OpenAgent.Router.Middleware;
using Xunit;

namespace OpenAgent.Router.Tests.Middleware;

public class RequestBodySnapshotTests
{
    [Fact]
    public async Task GetAsync_OversizedBody_LeavesRequestReadable()
    {
        string body = "{\"message\":\"" + new string('x', 2048) + "\"}";
        DefaultHttpContext context = CacheMiddlewareTestHelper.CreateContext(body);

        RequestBodySnapshot snapshot = await RequestBodySnapshot.GetAsync(context, 1024);

        Assert.True(snapshot.IsOversized);
        using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
        Assert.Equal(body, await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task GetAsync_RepeatedCall_ReusesRequestBodySnapshotAndRewindsBody()
    {
        DefaultHttpContext context = CacheMiddlewareTestHelper.CreateContext();

        Task<RequestBodySnapshot> first = RequestBodySnapshot.GetAsync(context, 1024);
        Task<RequestBodySnapshot> second = RequestBodySnapshot.GetAsync(context, 1024);
        RequestBodySnapshot snapshot = await first;

        Assert.Same(first, second);
        Assert.NotEmpty(snapshot.Digest);
        Assert.Equal(0, context.Request.Body.Position);
    }
}
