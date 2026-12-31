using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts;
using Sergin.MeterMinder.DeviceCommunication.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;
using Sergin.SharedKernel.Modules;

namespace Sergin.MeterMinder.DeviceCommunication;

public sealed class DeviceCommunicationModule : ISerginWebApiModule, ISerginWebUiModule
{
    public string Name => "DeviceCommunication";

    public string Schema => DeviceCommunicationDbContext.Schema;

    public Assembly ApplicationAssembly => DeviceCommunicationApplicationAssemblyReference.Assembly;

    public Assembly ContractsAssembly => DeviceCommunicationApplicationContractsAssemblyReference.Assembly;

    public Assembly ConfigurationsAssembly => DeviceCommunicationApplicationConfigurationsAssemblyReference.Assembly;

    public Assembly UiAssembly => DeviceCommunicationBlazorAssemblyReference.Assembly;

    public SerginNavGroup NavGroup => DeviceCommunicationNavigation.Group;

    public IReadOnlyCollection<SerginNavItem> NavItems => DeviceCommunicationNavigation.Items;

    public void AddServices(IServiceCollection services, IConfigurationSection configuration)
    {
        DeviceStandardCodeHandler.Register();
        services.AddSingleton(DeviceStandardRegistry.FromAssemblies(DeviceCommunicationIntegrations.Assemblies));
        foreach (Assembly integration in DeviceCommunicationIntegrations.Assemblies)
        {
            services.AddSingleton(TextSource.FromAssembly(integration, Name, TextOrigin.Application));
        }

        services.AddHostedService<DeviceStandardsCheck>();
        services.AddModuleDbContext<DeviceCommunicationDbContext, IDeviceCommunicationDbContext, IDeviceCommunicationUnitOfWork>(configuration, DeviceCommunicationDbContext.Schema);

        services.AddConnectionProfileDependencies();
        services.AddDeviceModelProfileDependencies();
        services.AddFirmwareObjectListDependencies();
        string connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Sergin:ConnectionStrings:Database' is not configured.");
        services.AddDeviceProfileDependencies(connectionString);
    }

    public Task MigrateAsync(IServiceProvider services) => services.MigrateDbContextAsync<DeviceCommunicationDbContext>();

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapConnectionProfileEndpoints();
        group.MapDeviceModelProfileEndpoints();
        group.MapDeviceProfileEndpoints();
    }
}
