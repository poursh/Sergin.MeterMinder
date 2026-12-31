using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists.Repositories;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists.Repositories.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.FirmwareObjectLists;

internal static class FirmwareObjectListInstallationExtensions
{
    internal static IServiceCollection AddFirmwareObjectListDependencies(this IServiceCollection services)
    {
        services.AddTransient<IFirmwareObjectListRepository, FirmwareObjectListRepository>();
        services.AddTransient<IFirmwareObjectListQueryRepository, FirmwareObjectListQueryRepository>();
        services.AddTransient<IDeviceObjectListReader, FirmwareObjectListQueryRepository>();
        services.AddScoped<PromoteCheck>();
        services.AddScoped<StandardObjects>();

        return services;
    }
}
