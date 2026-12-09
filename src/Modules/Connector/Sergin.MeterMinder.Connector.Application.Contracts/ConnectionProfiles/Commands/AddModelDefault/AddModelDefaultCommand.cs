using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.AddModelDefault;

/// <summary>Makes the record the default for a DeviceManagement device model.</summary>
public sealed record AddModelDefaultCommand(ConnectionProfileId Id, DeviceModelReference DeviceModelId)
    : ICommand<AddModelDefaultCommandResponse>, IAddValueCommand<ConnectionProfile, ConnectionProfileId, DeviceModelReference>;
