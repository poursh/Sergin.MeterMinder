using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>What a row asks the page to send: its command on an object, with the value the person entered, already confirmed.</summary>
/// <param name="Command">The row button that was pressed.</param>
/// <param name="CosemObject">The object the row belongs to.</param>
/// <param name="Value">
/// For a curated typed value, the text typed; for a shaped one, its JSON, in clear even when it holds a secret; for a free-form Set, the value as one data element (a typed text already built
/// into XML, or the raw XML typed); null when the command takes no value.
/// </param>
/// <param name="Clock">The clock value of a command that takes one; null otherwise.</param>
/// <param name="Selection">The date range of a "By date" read; null otherwise.</param>
/// <param name="Rows">How many of the newest rows a "Last rows" read asks for; null otherwise.</param>
/// <param name="MeterSelection">The meter and the times of a "By meter and date" read; null otherwise.</param>
/// <param name="ConfirmedName">The device's name as typed to confirm a strong command; null otherwise.</param>
public sealed record CosemRowSend(
    CosemRowCommand Command, CosemObjectDefinition CosemObject, string? Value, CosemClockValue? Clock, CosemSelection? Selection = null, int? Rows = null,
    CosemMeterSelection? MeterSelection = null, string? ConfirmedName = null);
