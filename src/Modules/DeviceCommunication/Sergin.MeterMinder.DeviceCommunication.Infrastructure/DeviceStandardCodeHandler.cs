using System.Data;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure;

/// <summary>Reads and writes a stored standard as its code in the raw SQL reads.</summary>
internal sealed class DeviceStandardCodeHandler : TypeHandler<DeviceStandardCode>
{
    /// <summary>For the whole process: Dapper keeps its handlers in statics. A second call changes nothing.</summary>
    public static void Register() => AddTypeHandler(new DeviceStandardCodeHandler());

    public override DeviceStandardCode Parse(object value) => new((string)value);

    public override void SetValue(IDbDataParameter parameter, DeviceStandardCode? value)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        parameter.Value = value?.Value;
    }
}
