using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.FirmwareObjectLists;

/// <summary>The FirmwareObjectList aggregate's texts.</summary>
public static class FirmwareObjectListTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "FirmwareObjectLists");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Firmware object list");
}
