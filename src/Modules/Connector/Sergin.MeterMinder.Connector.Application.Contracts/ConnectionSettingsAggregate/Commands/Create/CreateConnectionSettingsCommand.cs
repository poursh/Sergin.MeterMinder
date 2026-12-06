using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;

public sealed record CreateConnectionSettingsCommand(
    ConnectionSettingsName Name,
    ClientSap ClientSap,
    ClientSystemTitle ClientSystemTitle,
    SecurityPolicy SecurityPolicy,
    TimeoutSeconds ResponseTimeout,
    MaxPduSize MaxPduSize,
    bool IsDefault)
    : ICommand<CreateConnectionSettingsCommandResponse>, ICreateCommand<ConnectionSettings, ConnectionSettingsId>;
