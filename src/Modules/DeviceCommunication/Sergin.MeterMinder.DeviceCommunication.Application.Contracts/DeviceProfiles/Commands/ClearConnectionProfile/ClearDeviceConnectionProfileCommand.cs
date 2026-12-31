using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;

/// <summary>
/// Drops the connection profile a meter names itself, so it takes its model's again (else the default record). Requires
/// <c>permission.dc.devices.update</c>, and the version the page holds.
/// </summary>
/// <remarks>
/// The edit form's connection profile picker cannot be emptied once a record is chosen (a generated picker offers records
/// only), so going back to inheriting is this transition, on the detail page while the profile names one.
/// </remarks>
public sealed record ClearDeviceConnectionProfileCommand(DeviceProfileId Id)
    : ICommand<ClearDeviceConnectionProfileCommandResponse>, ITransitionCommand<DeviceProfile, DeviceProfileId>;
