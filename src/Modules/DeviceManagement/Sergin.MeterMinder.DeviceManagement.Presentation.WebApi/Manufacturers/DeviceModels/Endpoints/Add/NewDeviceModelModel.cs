using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.Add;

public record NewDeviceModelModel(string Name, DeviceKind Kind = DeviceKind.Meter);
