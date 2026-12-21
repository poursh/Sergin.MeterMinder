using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Firmware.Commands.GetAll;

// Untyped, so it names its text category itself; checked on the caller's current scope.
internal sealed class GetAllFirmwareVersionsQueryCommandConfiguration : ICommandConfiguration<GetAllFirmwareVersionsQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetAllFirmwareVersionsQueryCommand> builder) =>
        builder.RequirePermissions(ManufacturerPermissions.Read)
            .Texts(FirmwareVersionTexts.Category);
}
