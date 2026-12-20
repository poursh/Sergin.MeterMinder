namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

public sealed record GetAllFirmwareVersionsListItem(Guid Id, Guid DeviceModelId, string Version);
