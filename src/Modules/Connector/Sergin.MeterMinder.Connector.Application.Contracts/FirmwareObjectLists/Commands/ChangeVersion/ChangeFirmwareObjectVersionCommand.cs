using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.Connector.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;

/// <summary>Sets the interface class version of an object in the list, and makes it manual. Not found when the list does not hold it. Requires <c>permission.cn.firmware-object-lists.update</c>, and the version the page holds.</summary>
/// <remarks>A transition with its extra properties <c>NotShown</c>: hidden in the generated views, sent by the firmware page.</remarks>
public sealed record ChangeFirmwareObjectVersionCommand(FirmwareVersionReference Id, int ClassId, string Obis, int Version)
    : ICommand<ChangeFirmwareObjectVersionCommandResponse>, ITransitionCommand<FirmwareObjectList, FirmwareVersionReference>;
