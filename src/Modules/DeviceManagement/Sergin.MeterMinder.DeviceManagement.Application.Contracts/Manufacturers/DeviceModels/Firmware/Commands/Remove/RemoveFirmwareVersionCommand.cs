using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Commands;

namespace Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;

public sealed record RemoveFirmwareVersionCommand(ManufacturerId RootId, DeviceModelInternalId DeviceModelId, FirmwareVersionId Id)
    : ICommand<RemoveFirmwareVersionCommandResponse>,
        IRemoveChildCommand<Manufacturer, ManufacturerId, FirmwareVersion, FirmwareVersionId>;
