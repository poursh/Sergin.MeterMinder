using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Infrastructure.FirmwareObjectLists.Repositories;

namespace Sergin.MeterMinder.Connector.FirmwareObjectLists;

internal static class FirmwareObjectListInstallationExtensions
{
    internal static IServiceCollection AddFirmwareObjectListDependencies(this IServiceCollection services)
    {
        services.AddTransient<IFirmwareObjectListRepository, FirmwareObjectListRepository>();

        return services;
    }
}
