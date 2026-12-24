using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;

/// <param name="GatewayId">The gateway the meter is registered under, whether or not the caller can reach it.</param>
/// <param name="GatewayDeviceId">The gateway's device id text; null also when the gateway is out of the caller's reach.</param>
public sealed record DeviceQueryResponse(
    Guid Id, string DeviceId, Guid DeviceModelId, string DeviceModelName, Guid ManufacturerId, string ManufacturerName,
    Guid? ExpectedFirmwareId = null, string? ExpectedFirmwareVersion = null, DateOnly? ExpectedFirmwareReleaseDate = null,
    string? ReportedFirmware = null, DateTime? ReportedFirmwareAtUtc = null, FirmwareState FirmwareState = FirmwareState.NotReported,
    DeviceKind Kind = DeviceKind.Meter, Guid? GatewayId = null, string? GatewayDeviceId = null);
