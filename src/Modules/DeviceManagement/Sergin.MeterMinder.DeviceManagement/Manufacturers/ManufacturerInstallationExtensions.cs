using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Commands.GetAudit;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.Commands.GetOverview;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetAll;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Commands.GetOne;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetAll;
using Sergin.MeterMinder.DeviceManagement.Application.Manufacturers.DeviceModels.Firmware.Commands.GetList;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.DeviceModels.Firmware.Repositories.Queries;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.DeviceModels.Repositories.Queries;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.Repositories;
using Sergin.MeterMinder.DeviceManagement.Infrastructure.Manufacturers.Repositories.Queries;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.Add;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.GetAll;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.GetList;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.GetOne;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.Remove;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.DeviceModels.Endpoints.Rename;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.Create;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.Delete;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.GetAudit;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.GetList;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.GetOne;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.GetOverview;
using Sergin.MeterMinder.DeviceManagement.Presentation.WebApi.Manufacturers.Endpoints.Update;

namespace Sergin.MeterMinder.DeviceManagement.Manufacturers;

internal static class ManufacturerInstallationExtensions
{
    internal static IServiceCollection AddManufacturerDependencies(this IServiceCollection services)
    {
        services.AddTransient<IManufacturerRepository, ManufacturerRepository>();
        services.AddTransient<IManufacturerAllQueryRepository, ManufacturerQueryRepository>();
        services.AddTransient<IGetManufacturerQueryRepository, ManufacturerQueryRepository>();
        services.AddTransient<IGetManufacturerListQueryRepository, ManufacturerQueryRepository>();
        services.AddTransient<IGetManufacturerOverviewQueryRepository, ManufacturerQueryRepository>();
        services.AddTransient<IGetManufacturerAuditQueryRepository, ManufacturerQueryRepository>();
        // Device models are entities of this aggregate: they get a query repository of their own (reads owe
        // nothing to the aggregate boundary) but no write repository — writes go through the root above.
        services.AddTransient<IDeviceModelAllQueryRepository, DeviceModelQueryRepository>();
        services.AddTransient<IGetDeviceModelQueryRepository, DeviceModelQueryRepository>();
        services.AddTransient<IGetDeviceModelListQueryRepository, DeviceModelQueryRepository>();
        services.AddTransient<IGetFirmwareVersionListQueryRepository, FirmwareVersionQueryRepository>();
        services.AddTransient<IGetAllFirmwareVersionsQueryRepository, FirmwareVersionQueryRepository>();
        services.AddTransient<IGetAllDeviceModelsQueryRepository, DeviceModelQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapManufacturerEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new CreateManufacturerEndpoint().MapEndpoint(routeBuilder);
        new GetManufacturerEndpoint().MapEndpoint(routeBuilder);
        new GetManufacturerListEndpoint().MapEndpoint(routeBuilder);
        new DeleteManufacturerEndpoint().MapEndpoint(routeBuilder);
        new UpdateManufacturerEndpoint().MapEndpoint(routeBuilder);
        new GetManufacturerOverviewEndpoint().MapEndpoint(routeBuilder);
        new GetManufacturerAuditEndpoint().MapEndpoint(routeBuilder);
        new AddDeviceModelEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceModelEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceModelListEndpoint().MapEndpoint(routeBuilder);
        new GetAllDeviceModelsEndpoint().MapEndpoint(routeBuilder);
        new RenameDeviceModelEndpoint().MapEndpoint(routeBuilder);
        new RemoveDeviceModelEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
