using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.MeterProfiles.Commands.Update;

/// <summary>Names the meter and chooses its connection profile. A null name keeps the stored one (a name is never cleared).</summary>
public sealed record UpdateMeterProfileCommand(
    MeterProfileId Id,
    LogicalDeviceName? LogicalDeviceName,
    ConnectionProfileId ConnectionProfileId)
    : ICommand<UpdateMeterProfileCommandResponse>, IUpdateCommand<MeterProfile, MeterProfileId>;
