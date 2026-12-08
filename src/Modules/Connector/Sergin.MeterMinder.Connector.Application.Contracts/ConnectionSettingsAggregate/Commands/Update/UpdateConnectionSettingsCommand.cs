using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Update;

public sealed record UpdateConnectionSettingsCommand(
    ConnectionSettingsId Id,
    ConnectionSettingsName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault)
    : ICommand<UpdateConnectionSettingsCommandResponse>, IUpdateCommand<ConnectionSettings, ConnectionSettingsId>;
