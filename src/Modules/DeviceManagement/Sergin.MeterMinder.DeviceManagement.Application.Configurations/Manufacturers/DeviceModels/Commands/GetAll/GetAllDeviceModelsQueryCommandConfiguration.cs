using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.SharedKernel.Application.Commands.Configuration;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels.Commands.GetAll;

// Untyped, so it names its text category itself; checked on the caller's current scope.
internal sealed class GetAllDeviceModelsQueryCommandConfiguration : ICommandConfiguration<GetAllDeviceModelsQueryCommand>
{
    public void Configure(CommandConfigurationBuilder<GetAllDeviceModelsQueryCommand> builder) =>
        builder.RequirePermissions(ManufacturerPermissions.Read)
            .Texts(DeviceModelTexts.Category);
}
