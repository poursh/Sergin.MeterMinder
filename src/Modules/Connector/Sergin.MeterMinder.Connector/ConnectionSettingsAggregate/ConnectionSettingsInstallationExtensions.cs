using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Infrastructure.ConnectionSettingsAggregate.Repositories;
using Sergin.MeterMinder.Connector.Infrastructure.ConnectionSettingsAggregate.Repositories.Queries;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.AddModelDefault;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Create;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Delete;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.GetAudit;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.GetList;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.GetOne;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.RemoveModelDefault;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionSettingsAggregate.Endpoints.Update;

namespace Sergin.MeterMinder.Connector.ConnectionSettingsAggregate;

internal static class ConnectionSettingsInstallationExtensions
{
    internal static IServiceCollection AddConnectionSettingsDependencies(this IServiceCollection services)
    {
        services.AddTransient<IConnectionSettingsRepository, ConnectionSettingsRepository>();
        services.AddTransient<IConnectionSettingsAllQueryRepository, ConnectionSettingsQueryRepository>();
        services.AddTransient<IGetConnectionSettingsQueryRepository, ConnectionSettingsQueryRepository>();
        services.AddTransient<IGetConnectionSettingsListQueryRepository, ConnectionSettingsQueryRepository>();
        services.AddTransient<IGetConnectionSettingsAuditQueryRepository, ConnectionSettingsQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapConnectionSettingsEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new CreateConnectionSettingsEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionSettingsEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionSettingsListEndpoint().MapEndpoint(routeBuilder);
        new UpdateConnectionSettingsEndpoint().MapEndpoint(routeBuilder);
        new DeleteConnectionSettingsEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionSettingsAuditEndpoint().MapEndpoint(routeBuilder);
        new AddModelDefaultEndpoint().MapEndpoint(routeBuilder);
        new RemoveModelDefaultEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
