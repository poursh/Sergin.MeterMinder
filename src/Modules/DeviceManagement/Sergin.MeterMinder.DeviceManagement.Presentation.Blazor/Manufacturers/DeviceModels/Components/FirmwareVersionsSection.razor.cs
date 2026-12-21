using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Manufacturers.DeviceModels.Components;

/// <summary>
/// The manufacturer detail's stand-in for the firmware versions child: a firmware version is a child of a device model,
/// so the generated manufacturer views cannot nest it, and its panel is added to the model's page instead. The generated
/// views need the child declared; declaring it as drawn by this empty component keeps them from looking for a list,
/// forms and routes it does not have. It renders nothing.
/// </summary>
public sealed partial class FirmwareVersionsSection
{
    /// <summary>What the generated view hands a section: the root's record, its version and the reload.</summary>
    [Parameter]
    public AggregateViewContext? Context { get; set; }
}
