namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;

/// <param name="Id">The firmware version's id, which is the list's.</param>
public sealed record CreateFirmwareObjectListCommandResponse(Guid Id) : ICreatedResponse;
