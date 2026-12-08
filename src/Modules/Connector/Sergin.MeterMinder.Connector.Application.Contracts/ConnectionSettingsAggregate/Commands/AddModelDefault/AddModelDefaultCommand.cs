using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.AddModelDefault;

/// <summary>Makes the record the default for a DeviceManagement device model.</summary>
public sealed record AddModelDefaultCommand(ConnectionSettingsId Id, DeviceModelReference DeviceModelId)
    : ICommand<AddModelDefaultCommandResponse>, IAddValueCommand<ConnectionSettings, ConnectionSettingsId, DeviceModelReference>;
