using System.Reflection;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

namespace Sergin.MeterMinder.DeviceCommunication;

/// <summary>
/// The integrations every host of the Connector loads. The device standards and the texts of each assembly are found by reading
/// it: a new integration is one line here.
/// </summary>
public static class DeviceCommunicationIntegrations
{
    public static IReadOnlyList<Assembly> Assemblies { get; } = [typeof(Fid2Standard).Assembly, typeof(GoldcardDcuStandard).Assembly];
}
