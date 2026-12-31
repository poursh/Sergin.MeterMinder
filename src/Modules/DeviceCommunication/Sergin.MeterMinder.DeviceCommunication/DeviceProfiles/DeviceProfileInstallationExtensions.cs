using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceProfiles.Repositories;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Devices.Repositories;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceProfiles.Repositories.Queries;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearConnectionProfile;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.GetList;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetGatewayAddress;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Presentation.WebApi.DeviceProfiles.Endpoints.Update;

namespace Sergin.MeterMinder.DeviceCommunication.DeviceProfiles;

internal static class DeviceProfileInstallationExtensions
{
    /// <summary>The application name every host shares, so each reads the keys another stored.</summary>
    private const string DataProtectionApplicationName = "Sergin.MeterMinder";

    internal static IServiceCollection AddDeviceProfileDependencies(this IServiceCollection services, string connectionString)
    {
        // The host's one key ring, kept in dc.data_protection_keys: the device keys and anything else the host protects
        // (its cookies, its antiforgery tokens) share it.
        services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<DeviceCommunicationDbContext>();

        services.AddSingleton<DeviceKeyProtector>();
        services.AddSingleton<ICosemValueProtector, CosemValueProtector>();
        services.AddTransient<IDeviceProfileRepository, DeviceProfileRepository>();
        services.AddScoped<DeviceProfileReassessor>();
        services.AddScoped<DeviceProfileNameFiller>();
        services.AddScoped<DeviceProfileScopeCheck>();
        services.AddScoped<CosemRequestCheck>();
        services.AddScoped<CosemLimitsReader>();
        services.AddScoped<CosemRequestRunner>();
        services.AddOptions<CosemOptions>().BindConfiguration(CosemOptions.SectionName).ValidateOnStart();
        services.AddSingleton<IValidateOptions<CosemOptions>, CosemOptionsValidator>();
        services.AddTransient<IDeviceRepository, DeviceRepository>();
        services.AddTransient<ICosemRequestStore, CosemRequestStore>();
        services.AddSingleton<CosemResultSignal>();
        services.AddSingleton<ICosemResultSignal>(sp => sp.GetRequiredService<CosemResultSignal>());
        services.AddSingleton<IHostedService>(sp => new CosemResultListener(
            connectionString, sp.GetRequiredService<CosemResultSignal>(), sp.GetRequiredService<ILogger<CosemResultListener>>()));
        services.AddTransient<IDeviceProfileAllQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetDeviceProfileQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetDevicePresenceQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetGatewayAddressesQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetDeviceProfileListQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetFirmwareVersionOptionsQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<IGetDeviceProfileAuditQueryRepository, DeviceProfileQueryRepository>();
        services.AddTransient<ICosemRequestQueryRepository, CosemRequestQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapDeviceProfileEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new GetDeviceProfileEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceProfileListEndpoint().MapEndpoint(routeBuilder);
        new GetDeviceProfileAuditEndpoint().MapEndpoint(routeBuilder);
        new UpdateDeviceProfileEndpoint().MapEndpoint(routeBuilder);
        new SetDeviceKeysEndpoint().MapEndpoint(routeBuilder);
        new SetGatewayAddressEndpoint().MapEndpoint(routeBuilder);
        new ClearDeviceKeyEndpoint().MapEndpoint(routeBuilder);
        new SetDevicePasswordEndpoint().MapEndpoint(routeBuilder);
        new ClearDevicePasswordEndpoint().MapEndpoint(routeBuilder);
        new ClearDeviceConnectionProfileEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
