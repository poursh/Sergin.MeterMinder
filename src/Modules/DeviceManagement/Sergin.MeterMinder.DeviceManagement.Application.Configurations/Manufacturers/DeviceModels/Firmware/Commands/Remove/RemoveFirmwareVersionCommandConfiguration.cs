using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.Remove;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware.Commands.Remove;

// Guarded by the manufacturer's version (from the record's type) and permission: a firmware version is part of the
// Manufacturer aggregate.
internal sealed class RemoveFirmwareVersionCommandConfiguration : ICommandConfiguration<RemoveFirmwareVersionCommand>
{
    public void Configure(CommandConfigurationBuilder<RemoveFirmwareVersionCommand> builder) =>
        builder.RequirePermissions(ManufacturerPermissions.Update)
            .Texts(FirmwareVersionTexts.Category)
            .NotShown(command => command.DeviceModelId);
}
