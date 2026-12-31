namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;

public sealed record CreateConnectionProfileCommandResponse(Guid Id) : ICreatedResponse;
