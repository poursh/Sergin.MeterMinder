namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;

/// <summary>A live firmware version a device profile can be filtered by.</summary>
/// <param name="Id">DeviceManagement's id of the version.</param>
/// <param name="Version">The version text, from the copy.</param>
/// <param name="ModelName">The model's name, from the copy; null while the copy has no row for it.</param>
public sealed record FirmwareVersionOption(Guid Id, string Version, string? ModelName);
