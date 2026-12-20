using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware.Commands.GetList;

internal sealed class GetFirmwareVersionListQueryCommandConfiguration : ICommandConfiguration<GetFirmwareVersionListQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetFirmwareVersionListQueryCommand> builder) =>
        builder.RequirePermissions(ManufacturerPermissions.Read)
            .Texts(FirmwareVersionTexts.Category)
            .NotShown(command => command.DeviceModelId);
}
