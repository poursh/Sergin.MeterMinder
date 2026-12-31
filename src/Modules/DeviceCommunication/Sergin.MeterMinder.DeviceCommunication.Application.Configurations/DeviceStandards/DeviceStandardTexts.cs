using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceStandards;

/// <summary>
/// What the pages and the errors call a device standard, and what the pages say about it. The keys of an
/// <c>IDeviceStandard</c> (<c>NameKey</c>, <c>DescriptionKey</c>, <c>LogicalNameHintKey</c>) name texts declared here, or
/// ones an integration declares in the same category.
/// </summary>
public static class DeviceStandardTexts
{
    public static readonly TextCategory Category = TextCategory.Create("DeviceCommunication", "DeviceStandards");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly TextDefinition Generic = Category.Text("Generic", "Generic");

    public static readonly TextDefinition GenericDescription = Category.Text(
        "GenericDescription", "The system title of each device is entered by hand.");

    public static readonly TextDefinition GenericLogicalNameHint = Category.Text(
        "GenericLogicalNameHint", "1 to 16 printable ASCII characters.");

    /// <summary><c>UpdateDeviceModelProfileCommandValidator</c>: the standard is for gateways and the model is not known to be one.</summary>
    public static readonly TextDefinition ForGatewaysOnly = errors.Text(
        "ForGatewaysOnly", "{Standard} is only for gateway/DCU models.");
}
