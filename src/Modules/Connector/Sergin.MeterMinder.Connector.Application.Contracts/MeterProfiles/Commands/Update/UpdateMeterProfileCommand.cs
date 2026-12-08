using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.Update;

/// <summary>Names the meter and chooses its connection settings. A null name keeps the stored one (a name is never cleared).</summary>
public sealed record UpdateMeterProfileCommand(
    MeterProfileId Id,
    LogicalDeviceName? LogicalDeviceName,
    ConnectionSettingsId ConnectionSettingsId)
    : ICommand<UpdateMeterProfileCommandResponse>, IUpdateCommand<MeterProfile, MeterProfileId>;
