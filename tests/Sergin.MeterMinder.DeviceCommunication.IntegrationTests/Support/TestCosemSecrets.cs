using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemRequests;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;

/// <summary>What the module gives the listener besides the database: the shipped standards, and a protector with a key ring of this process.</summary>
internal static class TestCosemSecrets
{
    public static ICosemValueProtector Protector { get; } = new CosemValueProtector(new EphemeralDataProtectionProvider());

    private static DeviceStandardRegistry Standards { get; } = DeviceStandardRegistry.FromAssemblies(DeviceCommunicationIntegrations.Assemblies);

    public static CosemWorkSecrets Create() => new(Standards, Protector);

    public static IServiceCollection AddTestCosemSecrets(this IServiceCollection services)
        => services.AddSingleton(Standards).AddSingleton(Protector);
}
