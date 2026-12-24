using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;

public sealed record GetDeviceListItem(
    Guid Id, string DeviceId, Guid DeviceModelId, string DeviceModelName, Guid ManufacturerId, string ManufacturerName,
    string? ReportedFirmware = null, DateTime? ReportedFirmwareAtUtc = null, FirmwareState FirmwareState = FirmwareState.NotReported,
    Guid? ExpectedFirmwareId = null, DeviceKind Kind = DeviceKind.Meter);
