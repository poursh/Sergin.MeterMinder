using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Infrastructure.FirmwareObjectLists.Repositories;
using Sergin.MeterMinder.Connector.Infrastructure.FirmwareObjectLists.Repositories.Queries;

namespace Sergin.MeterMinder.Connector.FirmwareObjectLists;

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
