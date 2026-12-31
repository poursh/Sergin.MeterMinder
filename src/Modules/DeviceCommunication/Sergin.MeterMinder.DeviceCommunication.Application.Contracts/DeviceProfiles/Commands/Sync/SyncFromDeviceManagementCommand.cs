using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Sync;

/// <summary>
/// Syncs the Connector from DeviceManagement: copies every device model (with its manufacturer's name) and every device in
/// the run's scope into the copy of DM's names, where the copy is older than the run, and opens a Pending profile for every
/// listed device that has none: one created before DeviceManagement raised events, or one whose created event could not
/// open a profile for lack of settings. Pages DM's lists in process; idempotent. A task over the profiles' collection: it is
/// started (or scheduled) and runs in the background, at most once at a time per scope.
/// </summary>
public sealed record SyncFromDeviceManagementCommand : ITaskCommand<DeviceProfile>;
