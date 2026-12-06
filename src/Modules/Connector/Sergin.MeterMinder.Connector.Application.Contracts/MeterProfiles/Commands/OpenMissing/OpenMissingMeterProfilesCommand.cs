using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.OpenMissing;

/// <summary>
/// Opens a Pending profile for every device in the caller's current scope that has none: a device created before
/// DeviceManagement raised events, or one whose created event could not open a profile for lack of settings. Pages
/// DeviceManagement's device list in process; idempotent. Typed as a creation over the profiles' collection; it runs
/// inline, not as a task.
/// </summary>
public sealed record OpenMissingMeterProfilesCommand
    : ICommand<OpenMissingMeterProfilesCommandResponse>, ICreateCommand<MeterProfile, MeterProfileId>;
