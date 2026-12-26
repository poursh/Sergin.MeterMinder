using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceSimulator.Meters;

namespace Sergin.MeterMinder.DeviceSimulator;

public static class DeviceSimulatorServiceCollectionExtensions
{
    /// <summary>Runs the simulated meter fleet configured by <paramref name="simulatorSection"/>.</summary>
    public static IServiceCollection AddDeviceSimulator(this IServiceCollection services, IConfiguration simulatorSection)
    {
        services.AddOptions<SimulatorOptions>().Bind(simulatorSection).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SimulatorOptions>, SimulatorOptionsValidator>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new MeterStateStore(provider.GetRequiredService<IOptions<SimulatorOptions>>().Value.StateFile));
        services.AddSingleton<GatewayAssociations>();
        services.AddSingleton<GoldcardRecord>();
        services.AddHostedService<SimulatorFleet>();

        return services;
    }
}
