using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.RemoveModelDefault;

/// <summary>The record is no longer the default for a device model; its devices fall back to the default record.</summary>
public sealed record RemoveModelDefaultCommand(ConnectionSettingsId Id, DeviceModelReference DeviceModelId)
    : ICommand<RemoveModelDefaultCommandResponse>, IRemoveValueCommand<ConnectionSettings, ConnectionSettingsId, DeviceModelReference>;
