using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.RemoveModelDefault;

/// <summary>The record is no longer the default for a device model; its devices fall back to the default record.</summary>
public sealed record RemoveModelDefaultCommand(ConnectionProfileId Id, DeviceModelReference DeviceModelId)
    : ICommand<RemoveModelDefaultCommandResponse>, IRemoveValueCommand<ConnectionProfile, ConnectionProfileId, DeviceModelReference>;
