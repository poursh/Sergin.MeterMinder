using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.ConnectionProfiles.Repositories;
using Sergin.MeterMinder.Connector.Infrastructure.ConnectionProfiles.Repositories.Queries;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.AddModelDefault;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.Create;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.Delete;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.GetAudit;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.GetList;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.GetOne;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.RemoveModelDefault;
using Sergin.MeterMinder.Connector.Presentation.WebApi.ConnectionProfiles.Endpoints.Update;

namespace Sergin.MeterMinder.Connector.ConnectionProfiles;

internal static class ConnectionProfileInstallationExtensions
{
    internal static IServiceCollection AddConnectionProfileDependencies(this IServiceCollection services)
    {
        services.AddTransient<IConnectionProfileRepository, ConnectionProfileRepository>();
        services.AddTransient<IConnectionProfileAllQueryRepository, ConnectionProfileQueryRepository>();
        services.AddTransient<IGetConnectionProfileQueryRepository, ConnectionProfileQueryRepository>();
        services.AddTransient<IGetConnectionProfileListQueryRepository, ConnectionProfileQueryRepository>();
        services.AddTransient<IGetConnectionProfileAuditQueryRepository, ConnectionProfileQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapConnectionProfileEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new CreateConnectionProfileEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionProfileEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionProfileListEndpoint().MapEndpoint(routeBuilder);
        new UpdateConnectionProfileEndpoint().MapEndpoint(routeBuilder);
        new DeleteConnectionProfileEndpoint().MapEndpoint(routeBuilder);
        new GetConnectionProfileAuditEndpoint().MapEndpoint(routeBuilder);
        new AddModelDefaultEndpoint().MapEndpoint(routeBuilder);
        new RemoveModelDefaultEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
