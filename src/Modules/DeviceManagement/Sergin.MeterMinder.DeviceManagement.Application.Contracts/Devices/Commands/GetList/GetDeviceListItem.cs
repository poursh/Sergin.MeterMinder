using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetList;

/// <param name="GatewayId">The gateway the meter is registered under, whether or not the caller can reach it.</param>
/// <param name="GatewayDeviceId">The gateway's device id text; null also when the gateway is out of the caller's reach.</param>
public sealed record GetDeviceListItem(
    Guid Id, string DeviceId, Guid DeviceModelId, string DeviceModelName, Guid ManufacturerId, string ManufacturerName,
    string? ReportedFirmware = null, DateTime? ReportedFirmwareAtUtc = null, FirmwareState FirmwareState = FirmwareState.NotReported,
    Guid? ExpectedFirmwareId = null, DeviceKind Kind = DeviceKind.Meter,
    Guid? GatewayId = null, string? GatewayDeviceId = null);
