using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;

/// <summary>What the list of every device model may be sorted by; it has no filters, and its search reads both names.</summary>
public static class AllDeviceModelListFields
{
    public const string Name = "name";
    public const string ManufacturerName = "manufacturerName";

    public static ListFieldSet Set { get; } = ListFieldSet.Create(ListField.SortOnly(Name), ListField.SortOnly(ManufacturerName));
}
