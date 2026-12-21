using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;

public sealed record AddFirmwareVersionCommand(
    ManufacturerId RootId,
    DeviceModelInternalId DeviceModelId,
    FirmwareVersionText Version,
    DateOnly? ReleaseDate,
    FirmwareVersionNote? Note)
    : ICommand<AddFirmwareVersionCommandResponse>,
        IAddChildCommand<Manufacturer, ManufacturerId, FirmwareVersion, FirmwareVersionId>;
