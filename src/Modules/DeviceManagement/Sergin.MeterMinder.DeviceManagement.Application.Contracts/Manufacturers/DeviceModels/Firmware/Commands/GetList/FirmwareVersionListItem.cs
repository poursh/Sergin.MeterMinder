namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;

/// <param name="DevicesExpecting">Live devices, in every scope, that expect the version — a version still expected cannot be removed.</param>
public sealed record FirmwareVersionListItem(Guid Id, string Version, DateOnly? ReleaseDate, string? Note, int DevicesExpecting);
