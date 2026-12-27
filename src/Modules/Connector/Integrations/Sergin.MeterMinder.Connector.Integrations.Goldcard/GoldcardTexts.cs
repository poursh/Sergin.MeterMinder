using Sergin.MeterMinder.Connector.Application.Configurations.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Integrations.Goldcard;

/// <summary>The texts of the Goldcard integration.</summary>
public static class GoldcardTexts
{
    public static readonly TextDefinition DcuName = DeviceStandardTexts.Category.Text("GoldcardDcu", "Goldcard DCU");

    public static readonly TextDefinition DcuDescription = DeviceStandardTexts.Category.Text(
        "GoldcardDcuDescription", "The DCU signs in with a password. It needs no keys and no system title.");

    public static readonly TextDefinition DcuLogicalNameHint = DeviceStandardTexts.Category.Text(
        "GoldcardDcuLogicalNameHint", "The DCU number: 1 to 16 printable ASCII characters.");

    private static readonly TextCategory cosem = DeviceStandardTexts.Category.Child("Goldcard");

    private static readonly TextCategory objects = cosem.Child("Objects");

    public static readonly TextDefinition SerialNumber = objects.Text("SerialNumber", "DCU serial number");

    public static readonly TextDefinition FirmwareVersion = objects.Text("FirmwareVersion", "DCU firmware version");
}
