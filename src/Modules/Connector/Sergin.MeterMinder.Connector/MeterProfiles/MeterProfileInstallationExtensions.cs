using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;
using Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.MeterProfiles.Repositories;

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

        return services;
    }
}
