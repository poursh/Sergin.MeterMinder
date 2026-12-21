namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;

public sealed record AddFirmwareVersionCommandResponse(Guid Id) : ICreatedResponse;
