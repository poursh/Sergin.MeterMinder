using System.Globalization;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>This Connector process, as <c>cn.cosem_request.claimed_by</c> and <c>cn.device_presence.connector</c> name it.</summary>
internal static class ConnectorInstance
{
    public static string Name { get; } = string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}:{Environment.ProcessId}");
}
