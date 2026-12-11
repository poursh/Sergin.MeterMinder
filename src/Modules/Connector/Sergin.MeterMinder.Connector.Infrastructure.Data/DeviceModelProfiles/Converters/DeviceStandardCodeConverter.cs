using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceModelProfiles.Converters;

/// <summary>A standard as stored: its code text. A stored text no standard knows fails the load naming it.</summary>
internal sealed class DeviceStandardCodeConverter : ValueConverter<DeviceStandardCode, string>
{
    public DeviceStandardCodeConverter()
        : base(code => DeviceStandardCodeText.Of(code), stored => DeviceStandardCodeText.Parse(stored))
    {
    }
}
