using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

/// <summary>The texts of the FID2 integration.</summary>
public static class Fid2Texts
{
    public static readonly TextDefinition Name = DeviceStandardTexts.Category.Text("Fid2", "FID2");

    public static readonly TextDefinition Description = DeviceStandardTexts.Category.Text(
        "Fid2Description", "The system title of each device is derived from its name.");

    public static readonly TextDefinition LogicalNameHint = DeviceStandardTexts.Category.Text(
        "Fid2LogicalNameHint", "Three letters, then 13 digits, such as SRG0010712345678.");
}
