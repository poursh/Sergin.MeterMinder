namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;

public sealed record CreateConnectionSettingsCommandResponse(Guid Id) : ICreatedResponse;
