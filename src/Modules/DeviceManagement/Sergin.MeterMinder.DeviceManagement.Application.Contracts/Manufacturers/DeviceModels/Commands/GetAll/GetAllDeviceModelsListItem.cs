namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;

public sealed record GetAllDeviceModelsListItem(Guid Id, string Name, Guid ManufacturerId, string ManufacturerName);
