using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.Connector.Application.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.DeviceModelProfiles.Repositories;
using Sergin.MeterMinder.Connector.Infrastructure.DeviceModelProfiles.Repositories.Queries;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearKey;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearPassword;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetAudit;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetList;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetOne;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetKeys;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetPassword;
using Sergin.MeterMinder.Connector.Presentation.WebApi.DeviceModelProfiles.Endpoints.Update;

namespace Sergin.MeterMinder.Connector.DeviceModelProfiles;

internal static class DeviceModelProfileInstallationExtensions
{
    internal static IServiceCollection AddDeviceModelProfileDependencies(this IServiceCollection services)
    {
        services.AddTransient<IDeviceModelProfileRepository, DeviceModelProfileRepository>();
        services.AddTransient<IDeviceModelProfileAllQueryRepository, DeviceModelProfileQueryRepository>();
        services.AddTransient<IGetDeviceModelProfileQueryRepository, DeviceModelProfileQueryRepository>();
        services.AddTransient<IGetDeviceModelProfileByModelQueryRepository, DeviceModelProfileQueryRepository>();
        services.AddTransient<IGetDeviceModelProfileListQueryRepository, DeviceModelProfileQueryRepository>();
        services.AddTransient<IGetDeviceModelProfileAuditQueryRepository, DeviceModelProfileQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapDeviceModelProfileEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new GetDeviceModelProfileEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceModelProfileListEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceModelProfileAuditEndpoint().MapEndpoint(routeBuilder);
        new UpdateDeviceModelProfileEndpoint().MapEndpoint(routeBuilder);
        new SetDefaultKeysEndpoint().MapEndpoint(routeBuilder);
        new ClearDefaultKeyEndpoint().MapEndpoint(routeBuilder);
        new SetDefaultPasswordEndpoint().MapEndpoint(routeBuilder);
        new ClearDefaultPasswordEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
