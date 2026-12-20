namespace OpenAgent.Router.Routing;

internal sealed class EndpointRecoveryService(EndpointHealthTracker health, IEngineReadinessProbe probe)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            await health.ProbeDueEndpointsAsync(probe, stoppingToken).ConfigureAwait(false);
        }
    }
}
