using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Sync;

/// <summary>
/// Syncs the Connector from DeviceManagement: copies every device model (with its manufacturer's name) and every device in
/// the caller's current scope into the copy of DM's names, where the copy is older than the run, and opens a Pending
/// profile for every listed device that has none: one created before DeviceManagement raised events, or one whose created
/// event could not open a profile for lack of settings. Pages DM's lists in process; idempotent. Typed as a creation over
/// the profiles' collection; it runs inline, not as a task.
/// </summary>
public sealed record SyncFromDeviceManagementCommand
    : ICommand<SyncFromDeviceManagementCommandResponse>, ICreateCommand<DeviceProfile, DeviceProfileId>;
