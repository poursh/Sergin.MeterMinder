using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>What a row asks the page to send: its command on an object, with the value the person entered, already confirmed.</summary>
/// <param name="Command">The row button that was pressed.</param>
/// <param name="Object">The object the row belongs to.</param>
/// <param name="Value">
/// For a curated typed value, the text typed; for a free-form Set, the value as one data element (a typed text already built
/// into XML, or the raw XML typed); null when the command takes no value.
/// </param>
/// <param name="Clock">The clock value of a command that takes one; null otherwise.</param>
#pragma warning disable CA1720 // the COSEM object, named as the components' contract names it
public sealed record CosemRowSend(CosemRowCommand Command, CosemObjectDefinition Object, string? Value, CosemClockValue? Clock);
#pragma warning restore CA1720
