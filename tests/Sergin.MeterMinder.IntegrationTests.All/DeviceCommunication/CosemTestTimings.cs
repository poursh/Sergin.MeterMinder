using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The COSEM task timings for the whole test host, shortened so the expiry and silence tests take seconds, not a minute:
/// unclaimed 10 s (the least the options allow), poll 1 s, claimed grace 3 s. Set as environment variables when the assembly loads, before the shared
/// host builds (the shared factory lives in the SharedKernel submodule and sets only the connection string), the same way
/// the connection string reaches it.
/// </summary>
internal static class CosemTestTimings
{
    public const int UnclaimedSeconds = CosemOptions.MinUnclaimedSeconds;
    public const int PollSeconds = 1;
    public const int ClaimedGraceSeconds = 3;

    /// <summary>The windows a request is measured against here, with no connection profile's response timeout added.</summary>
    public static CosemLimits Limits { get; } = new(TimeSpan.FromSeconds(UnclaimedSeconds), TimeSpan.FromSeconds(ClaimedGraceSeconds));

    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries", Justification = "A test assembly: the settings must exist before xUnit builds the shared host.")]
    internal static void Set()
    {
        Environment.SetEnvironmentVariable("Sergin__Connector__Cosem__UnclaimedSeconds", UnclaimedSeconds.ToString(CultureInfo.InvariantCulture));
        Environment.SetEnvironmentVariable("Sergin__Connector__Cosem__PollSeconds", PollSeconds.ToString(CultureInfo.InvariantCulture));
        Environment.SetEnvironmentVariable("Sergin__Connector__Cosem__ClaimedGraceSeconds", ClaimedGraceSeconds.ToString(CultureInfo.InvariantCulture));
    }
}
