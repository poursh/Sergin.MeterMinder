namespace Sergin.MeterMinder.Connector.Application.Contracts.ConnectionProfiles.Commands.Create;

public sealed record CreateConnectionProfileCommandResponse(Guid Id) : ICreatedResponse;
