using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceStandards;

/// <summary>What the pages and the errors call a device standard. <c>IDeviceStandard.NameKey</c> names one of these keys.</summary>
public static class DeviceStandardTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "DeviceStandards");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly TextDefinition Generic = Category.Text("Generic", "Generic");

    public static readonly TextDefinition Fid2 = Category.Text("Fid2", "FID2");

    public static readonly TextDefinition GoldcardDcu = Category.Text("GoldcardDcu", "Goldcard DCU");

    /// <summary><c>UpdateDeviceModelProfileCommandValidator</c>: the standard is for gateways and the model is not known to be one.</summary>
    public static readonly TextDefinition ForGatewaysOnly = errors.Text(
        "ForGatewaysOnly", "{Standard} is only for gateway/DCU models.");
}
