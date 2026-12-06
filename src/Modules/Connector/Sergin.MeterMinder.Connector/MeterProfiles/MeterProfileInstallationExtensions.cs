using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.MeterProfiles;
using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetAudit;
using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.MeterProfiles.Commands.GetOne;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.MeterProfiles.Repositories;
using Sergin.MeterMinder.Connector.Infrastructure.MeterProfiles.Repositories.Queries;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.GetAudit;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.GetList;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.GetOne;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.OpenMissing;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.SetKeys;
using Sergin.MeterMinder.Connector.Presentation.WebApi.MeterProfiles.Endpoints.Update;

namespace Sergin.MeterMinder.Connector.MeterProfiles;

internal static class MeterProfileInstallationExtensions
{
    /// <summary>The application name every host shares, so each reads the keys another stored.</summary>
    private const string DataProtectionApplicationName = "Sergin.MeterMinder";

    internal static IServiceCollection AddMeterProfileDependencies(this IServiceCollection services)
    {
        // The host's one key ring, kept in cn.data_protection_keys: the meter keys and anything else the host protects
        // (its cookies, its antiforgery tokens) share it.
        services.AddDataProtection()
            .SetApplicationName(DataProtectionApplicationName)
            .PersistKeysToDbContext<ConnectorDbContext>();

        services.AddSingleton<MeterKeyProtector>();
        services.AddTransient<IMeterProfileRepository, MeterProfileRepository>();
        services.AddTransient<IMeterProfileAllQueryRepository, MeterProfileQueryRepository>();
        services.AddTransient<IGetMeterProfileQueryRepository, MeterProfileQueryRepository>();
        services.AddTransient<IGetMeterProfileListQueryRepository, MeterProfileQueryRepository>();
        services.AddTransient<IGetMeterProfileAuditQueryRepository, MeterProfileQueryRepository>();

        return services;
    }

    internal static IEndpointRouteBuilder MapMeterProfileEndpoints(this IEndpointRouteBuilder routeBuilder)
    {
        new GetMeterProfileEndpoint().MapEndpoint(routeBuilder);
        new GetMeterProfileListEndpoint().MapEndpoint(routeBuilder);
        new GetMeterProfileAuditEndpoint().MapEndpoint(routeBuilder);
        new UpdateMeterProfileEndpoint().MapEndpoint(routeBuilder);
        new SetMeterKeysEndpoint().MapEndpoint(routeBuilder);
        new OpenMissingMeterProfilesEndpoint().MapEndpoint(routeBuilder);

        return routeBuilder;
    }
}
