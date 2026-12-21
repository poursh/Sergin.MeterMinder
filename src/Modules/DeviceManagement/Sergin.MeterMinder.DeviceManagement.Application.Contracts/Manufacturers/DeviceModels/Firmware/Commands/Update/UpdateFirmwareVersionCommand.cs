using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Update;

public sealed record UpdateFirmwareVersionCommand(
    ManufacturerId RootId,
    DeviceModelInternalId DeviceModelId,
    FirmwareVersionId Id,
    FirmwareVersionText Version,
    DateOnly? ReleaseDate,
    FirmwareVersionNote? Note)
    : ICommand<UpdateFirmwareVersionCommandResponse>,
        IUpdateCommand<Manufacturer, ManufacturerId, FirmwareVersion, FirmwareVersionId>;
