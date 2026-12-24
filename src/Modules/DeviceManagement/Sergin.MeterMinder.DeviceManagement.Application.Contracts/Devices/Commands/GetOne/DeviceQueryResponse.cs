using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Commands.GetOne;

public sealed record DeviceQueryResponse(
    Guid Id, string DeviceId, Guid DeviceModelId, string DeviceModelName, Guid ManufacturerId, string ManufacturerName,
    Guid? ExpectedFirmwareId = null, string? ExpectedFirmwareVersion = null, DateOnly? ExpectedFirmwareReleaseDate = null,
    string? ReportedFirmware = null, DateTime? ReportedFirmwareAtUtc = null, FirmwareState FirmwareState = FirmwareState.NotReported,
    DeviceKind Kind = DeviceKind.Meter);
