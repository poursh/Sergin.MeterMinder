using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations;
using Sergin.MeterMinder.Connector.Application.Contracts;
using Sergin.MeterMinder.Connector.ConnectionProfiles;
using Sergin.MeterMinder.Connector.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Infrastructure;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.MeterMinder.Connector.Infrastructure.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.DeviceProfiles;
using Sergin.MeterMinder.Connector.FirmwareObjectLists;
using Sergin.MeterMinder.Connector.Presentation.Blazor;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Infrastructure.Data.EFCore;
using Sergin.SharedKernel.Modules;

namespace Sergin.MeterMinder.Connector;

public sealed class ConnectorModule : ISerginWebApiModule, ISerginWebUiModule
{
    public string Name => "Connector";

    public string Schema => ConnectorDbContext.Schema;

    public Assembly ApplicationAssembly => ConnectorApplicationAssemblyReference.Assembly;

    public Assembly ContractsAssembly => ConnectorApplicationContractsAssemblyReference.Assembly;

    public Assembly ConfigurationsAssembly => ConnectorApplicationConfigurationsAssemblyReference.Assembly;

    public Assembly UiAssembly => ConnectorBlazorAssemblyReference.Assembly;

    public SerginNavGroup NavGroup => ConnectorNavigation.Group;

    public IReadOnlyCollection<SerginNavItem> NavItems => ConnectorNavigation.Items;

    public void AddServices(IServiceCollection services, IConfigurationSection configuration)
    {
        DeviceStandardCodeHandler.Register();
        services.AddSingleton(DeviceStandardRegistry.FromAssemblies(ConnectorIntegrations.Assemblies));
        foreach (Assembly integration in ConnectorIntegrations.Assemblies)
        {
            services.AddSingleton(TextSource.FromAssembly(integration, Name, TextOrigin.Application));
        }

        services.AddHostedService<DeviceStandardsCheck>();
        services.AddModuleDbContext<ConnectorDbContext, IConnectorDbContext, IConnectorUnitOfWork>(configuration, ConnectorDbContext.Schema);

        services.AddConnectionProfileDependencies();
        services.AddDeviceModelProfileDependencies();
        services.AddFirmwareObjectListDependencies();
        string connectionString = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Connection string 'Sergin:ConnectionStrings:Database' is not configured.");
        services.AddDeviceProfileDependencies(connectionString);
    }

    public Task MigrateAsync(IServiceProvider services) => services.MigrateDbContextAsync<ConnectorDbContext>();

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapConnectionProfileEndpoints();
        group.MapDeviceModelProfileEndpoints();
        group.MapDeviceProfileEndpoints();
    }
}
