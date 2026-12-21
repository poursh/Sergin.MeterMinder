using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Add;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware.Commands.Add;

// Guarded by the manufacturer's version (from the record's type) and permission: a firmware version is part of the
// Manufacturer aggregate.
internal sealed class AddFirmwareVersionCommandConfiguration : ICommandConfiguration<AddFirmwareVersionCommand>
{
    public void Configure(CommandConfigurationBuilder<AddFirmwareVersionCommand> builder) =>
        builder.RequirePermissions(ManufacturerPermissions.Update)
            .Texts(FirmwareVersionTexts.Category)
            .NotShown(command => command.DeviceModelId);
}
