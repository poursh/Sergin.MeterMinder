namespace Sergin.MeterMinder.Hosts.DeviceCommunication.Connector;

public static class HostExitCodeExtensions
{
    /// <summary>
    /// Runs the host until it stops, and gives the exit code of the process: 1 when a background service failed, such as a
    /// listener whose port is taken, else 0. A failed service only stops the host, which by itself ends the process with 0, so a
    /// restart policy like Compose's <c>on-failure</c> would leave the Connector down.
    /// </summary>
    public static async Task<int> RunForExitCodeAsync(this IHost host)
    {
        ArgumentNullException.ThrowIfNull(host);

        // Before the run: it disposes the host when it ends.
        BackgroundService[] services = [.. host.Services.GetServices<IHostedService>().OfType<BackgroundService>()];
        bool HasFailed() => services.Any(service => service.ExecuteTask is { IsFaulted: true });

        try
        {
            await host.RunAsync();
        }
        catch (OperationCanceledException) when (HasFailed())
        {
            // The service failed before the start was over, which cancels the start.
        }

        return HasFailed() ? 1 : 0;
    }
}
