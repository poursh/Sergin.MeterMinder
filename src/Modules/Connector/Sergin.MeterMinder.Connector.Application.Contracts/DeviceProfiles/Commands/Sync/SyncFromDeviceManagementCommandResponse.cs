namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;

/// <param name="DevicesCopied">How many devices this run wrote into the copy of DM's names (new or older rows).</param>
/// <param name="ModelsCopied">How many device models this run wrote into the copy.</param>
/// <param name="ProfilesOpened">How many device profiles this run opened.</param>
/// <param name="ModelProfilesOpened">How many device model profiles this run opened.</param>
public sealed record SyncFromDeviceManagementCommandResponse(int DevicesCopied, int ModelsCopied, int ProfilesOpened, int ModelProfilesOpened);
