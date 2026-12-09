using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;

/// <summary>The DeviceModelProfile aggregate's name; its fields and messages are declared with the slices that show them.</summary>
public static class DeviceModelProfileTexts
{
    public static readonly TextCategory Category = TextCategory.Create("Connector", "DeviceModelProfiles");

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device model profile");
}
