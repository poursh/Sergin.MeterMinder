using System.Reflection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Application.Configurations;
using Sergin.MeterMinder.Connector.Application.Contracts;
using Sergin.MeterMinder.Connector.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.MeterMinder.Connector.MeterProfiles;
using Sergin.MeterMinder.Connector.Presentation.Blazor;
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
        services.AddModuleDbContext<ConnectorDbContext, IConnectorDbContext, IConnectorUnitOfWork>(configuration, ConnectorDbContext.Schema);

        services.AddConnectionSettingsDependencies();
        services.AddMeterProfileDependencies();
    }

    public Task MigrateAsync(IServiceProvider services) => services.MigrateDbContextAsync<ConnectorDbContext>();

    public void MapEndpoints(RouteGroupBuilder group)
    {
        group.MapConnectionSettingsEndpoints();
        group.MapMeterProfileEndpoints();
    }
}
