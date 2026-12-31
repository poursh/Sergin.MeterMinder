using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles.Repositories;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles.Repositories.Queries;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetList;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceModelProfiles.Endpoints.Update;

namespace Sergin.MeterMinder.DeviceCommunication.DeviceModelProfiles;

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
