using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles;

/// <summary>
/// The sign that says whether a device is connected, for every page that shows it: its text, how it is read, and how often.
/// </summary>
internal static class DevicePresenceSign
{
    /// <summary>How often an open page reads it again.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The sign of a state; null when there is none to show. No state of a gateway the reader may not see, as no page names it either.
    /// </summary>
    public static (TextDefinition Text, bool Connected)? Of(DevicePresenceQueryResponse? presence) => presence switch
    {
        null => null,
        { GatewayDeviceId: null } => presence.ConnectedSinceUtc is null
            ? (DeviceProfileUiTexts.NotConnected, false)
            : (DeviceProfileUiTexts.Connected, true),
        { GatewayConnected: true } => (DeviceProfileUiTexts.GatewayConnected, true),
        { GatewayConnected: false } => (DeviceProfileUiTexts.GatewayNotConnected, false),
        _ => null,
    };

    /// <summary>
    /// Reads the state of a device, and nothing else. A refusal (the reader lacks the right, or the device or its profile is gone)
    /// is an answer too: no state. Not <c>Answered</c> when the read failed otherwise: the page keeps what it shows.
    /// </summary>
    public static async Task<(bool Answered, DevicePresenceQueryResponse? Presence)> ReadAsync(ISerginDispatcher dispatcher, Guid device)
    {
        ErrorOr<DevicePresenceQueryResponse> result = await dispatcher.SendAsync(new GetDevicePresenceQueryCommand(device));

        return result.IsError
            ? (result.FirstError.Type is ErrorType.Forbidden or ErrorType.NotFound, null)
            : (true, result.Value);
    }

    /// <summary>
    /// One read after another until the page is <paramref name="gone"/> or the timer disposed: a slow answer delays the next read, it
    /// never meets it. Nothing awaits a tick, so <paramref name="read"/> must not throw.
    /// </summary>
    public static async Task PollAsync(PeriodicTimer timer, Func<bool> gone, Func<Task> read)
    {
        try
        {
            while (!gone() && await timer.WaitForNextTickAsync())
            {
                await read();
            }
        }
        catch (ObjectDisposedException)
        {
            // Disposed between ticks.
        }
    }
}
