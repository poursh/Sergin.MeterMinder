using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.Clear;

/// <summary>Empties the list, and makes it manual. The version keeps an empty list, so a meter that lists objects then differs from it. Requires <c>permission.cn.firmware-object-lists.update</c>, and the version the page holds.</summary>
/// <remarks>A transition with its extra properties <c>NotShown</c>: hidden in the generated views, sent by the firmware page.</remarks>
public sealed record ClearFirmwareObjectListCommand(FirmwareVersionReference Id)
    : ICommand<ClearFirmwareObjectListCommandResponse>, ITransitionCommand<FirmwareObjectList, FirmwareVersionReference>;
