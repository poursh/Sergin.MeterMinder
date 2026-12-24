using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Localizations;
using FirmwareStateKind = Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.FirmwareState;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Devices;

/// <summary>
/// The Device aggregate's texts: one field per command property and list field a person sees (a list column and a
/// filter chip read the field of their <c>DeviceListFields</c> id), and its name. The texts only the pages show are
/// <c>DeviceUiTexts</c>, in the Blazor RCL, on this category.
/// </summary>
public static class DeviceTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceManagement", "Devices");

    public static readonly FieldText DeviceId = Category.Field("DeviceId", "Device ID");

    public static readonly FieldText DeviceModelId = Category.Field("DeviceModelId", "Model", placeholder: "Select a model");

    public static readonly FieldText DeviceModelName = Category.Field("DeviceModelName", "Model");

    public static readonly FieldText ManufacturerId =
        Category.Field("ManufacturerId", "Manufacturer", placeholder: "Select a manufacturer");

    public static readonly FieldText ManufacturerName = Category.Field("ManufacturerName", "Manufacturer");

    /// <summary>The list column, filter and detail field of the model's kind.</summary>
    public static readonly FieldText Kind = Category.Field("Kind", "Type");

    public static readonly EnumTexts<DeviceKind> KindValues = Category.Values(
        (DeviceKind.Meter, "Meter", null),
        (DeviceKind.Gateway, "Gateway/DCU", null));

    public static readonly FieldText ScopeId = Category.Field("ScopeId", "Scope");

    public static readonly FieldText CreatedAtUtc = Category.Field("CreatedAtUtc", "Created");

    /// <summary>The list column and the detail field of the firmware state; also the sort and equals filter id's label.</summary>
    public static readonly FieldText FirmwareState = Category.Field("FirmwareState", "Firmware");

    public static readonly EnumTexts<FirmwareStateKind> FirmwareStateValues = Category.Values(
        (FirmwareStateKind.NotReported, "Not reported", null),
        (FirmwareStateKind.NoVersionsDefined, "No versions defined", null),
        (FirmwareStateKind.Matches, "Matches", null),
        (FirmwareStateKind.Unknown, "Unknown version", null),
        (FirmwareStateKind.Differs, "Differs", null),
        (FirmwareStateKind.NotExpected, "Not expected", null));

    /// <summary>The mismatch filter's label and its chip's field name.</summary>
    public static readonly FieldText FirmwareMismatch = Category.Field("FirmwareMismatch", "Firmware mismatch");

    public static readonly FieldText ReportedFirmware = Category.Field("ReportedFirmware", "Reported firmware");

    public static readonly FieldText ReportedFirmwareAtUtc = Category.Field("ReportedFirmwareAtUtc", "Reported at");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device");

    private static readonly TextCategory errors = Category.Child("Errors");

    /// <summary><c>SetDeviceExpectedFirmwareCommandValidator</c>: the version is not a live one of the device's model.</summary>
    public static readonly TextDefinition FirmwareOfOtherModel =
        errors.Text("FirmwareOfOtherModel", "The firmware version is not one of the device's model.");

}
