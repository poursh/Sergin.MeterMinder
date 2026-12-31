using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.DeviceModelProfiles.Converters;

/// <summary>A standard as stored: its code text. Whether a standard with that code is loaded is asked when it is used.</summary>
internal sealed class DeviceStandardCodeConverter : ValueConverter<DeviceStandardCode, string>
{
    public DeviceStandardCodeConverter()
        : base(code => code.Value, stored => new DeviceStandardCode(stored))
    {
    }
}
