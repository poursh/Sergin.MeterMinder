using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands.Queries;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;

/// <summary>
/// One model's firmware versions, newest release date first (no date last), then by version text. Not paged: a model
/// has a handful of versions.
/// </summary>
public sealed record GetFirmwareVersionListQueryCommand(ManufacturerId RootId, DeviceModelInternalId DeviceModelId)
    : IQuery<IReadOnlyList<FirmwareVersionListItem>>,
        IChildListOf<Manufacturer, ManufacturerId, FirmwareVersion>;
