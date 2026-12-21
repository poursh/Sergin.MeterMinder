using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

/// <summary>What the list of every firmware version may be sorted by; it has no filters, and its search reads the version text.</summary>
public static class AllFirmwareVersionListFields
{
    public const string Version = "version";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(ListField.SortOnly(Version));
}
