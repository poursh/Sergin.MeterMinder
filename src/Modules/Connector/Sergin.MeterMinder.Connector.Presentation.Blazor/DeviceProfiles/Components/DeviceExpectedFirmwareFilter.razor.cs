using Microsoft.AspNetCore.Components;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Components;

/// <summary>
/// The filter component of the device profile list's <c>expectedFirmwareId</c> field. A generated list refuses an Identifier filter
/// with no picker at host start, and firmware versions have no list query to generate one from. It draws nothing until there is
/// a query for its options; the field itself is filtered through the list query.
/// </summary>
public sealed partial class DeviceExpectedFirmwareFilter
{
    [Parameter]
    public Guid? Value { get; set; }

    [Parameter]
    public EventCallback<Guid?> ValueChanged { get; set; }
}
