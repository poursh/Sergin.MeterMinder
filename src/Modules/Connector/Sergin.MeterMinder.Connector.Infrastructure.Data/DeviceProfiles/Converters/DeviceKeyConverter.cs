using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles.Converters;

/// <summary>A meter key as stored: its protected bytes, never the key itself.</summary>
internal sealed class DeviceKeyConverter(DeviceKeyProtector protector) : ValueConverter<DeviceKey, byte[]>(
    key => protector.Protect(key.Value),
    stored => new DeviceKey(protector.Unprotect(stored)));
