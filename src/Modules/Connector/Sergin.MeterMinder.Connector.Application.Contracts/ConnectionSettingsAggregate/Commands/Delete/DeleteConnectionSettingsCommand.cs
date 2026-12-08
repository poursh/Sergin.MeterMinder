using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Delete;

public sealed record DeleteConnectionSettingsCommand(ConnectionSettingsId Id)
    : ICommand<DeleteConnectionSettingsCommandResponse>, IDeleteCommand<ConnectionSettings, ConnectionSettingsId>, ISelectable;
