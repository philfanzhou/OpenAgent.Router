using OpenAgent.Router.Routing;
using Xunit;

namespace OpenAgent.Router.Tests.Routing;

public class EndpointHealthTrackerTests
{
    [Fact]
    public void IsAvailable_FailureThresholdAndCooldown_QuarantinesTemporarily()
    {
        MutableTimeProvider timeProvider = new(DateTimeOffset.UtcNow);
        EndpointHealthTracker tracker = new(
            2,
            TimeSpan.FromSeconds(30),
            timeProvider);

        tracker.ReportFailure("http://engine");
        Assert.True(tracker.IsAvailable("http://engine"));
        tracker.ReportFailure("http://engine");
        Assert.False(tracker.IsAvailable("http://engine"));

        timeProvider.Advance(TimeSpan.FromSeconds(31));

        Assert.True(tracker.IsAvailable("http://engine"));
    }

    [Fact]
    public void DefaultThreshold_RequiresTwo503ResponsesAndKeepsTransportFailuresSeparate()
    {
        var tracker = new EndpointHealthTracker(1, TimeSpan.FromSeconds(30), TimeProvider.System);
        const string endpoint = "http://engine";
        tracker.ReportFailure(endpoint);
        Assert.False(tracker.IsAvailable(endpoint));
        Assert.False(tracker.IsChatQuarantined(endpoint));
        tracker.ReportSuccess(endpoint);
        Assert.False(tracker.ReportChatResponse(endpoint, 503));
        Assert.True(tracker.IsAvailable(endpoint));
        Assert.True(tracker.ReportChatResponse(endpoint, 503));
        Assert.True(tracker.IsChatQuarantined(endpoint));
    }

    [Fact]
    public async Task Consecutive503s_ExcludeOnlyFailedEngineUntilSuccessfulProbe()
    {
        var clock = new MutableTimeProvider(DateTimeOffset.UtcNow);
        var tracker = new EndpointHealthTracker(3, TimeSpan.FromSeconds(30), clock);
        string[] engines = ["http://a", "http://b"];
        string Pick() => engines.First(tracker.IsAvailable);
        Assert.False(tracker.ReportChatResponse(Pick(), 503));
        tracker.ReportChatResponse(Pick(), 200);
        Assert.False(tracker.ReportChatResponse(Pick(), 503));
        Assert.False(tracker.ReportChatResponse(Pick(), 503));
        Assert.True(tracker.ReportChatResponse(Pick(), 503));
        Assert.Equal(engines[1], Pick());

        clock.Advance(TimeSpan.FromSeconds(31));
        tracker.ReportSuccess(engines[0]);
        tracker.ReportChatResponse(engines[0], 200);
        var probe = new RecoveryProbe();
        await tracker.ProbeDueEndpointsAsync(probe, default);
        Assert.Equal(engines[1], Pick());
        probe.Ready = true;
        clock.Advance(TimeSpan.FromSeconds(31));
        await tracker.ProbeDueEndpointsAsync(probe, default);
        Assert.Equal(engines[0], Pick());
    }

    private sealed class RecoveryProbe : IEngineReadinessProbe
    {
        public bool Ready { get; set; }
        public Task<bool> IsReadyAsync(string endpoint, CancellationToken cancellationToken = default)
        {
            Assert.Equal("http://a", endpoint);
            return Task.FromResult(Ready);
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;

        internal void Advance(TimeSpan duration)
        {
            utcNow += duration;
        }
    }
}
