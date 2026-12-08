using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.MeterProfiles.Converters;

/// <summary>A meter key as stored: its protected bytes, never the key itself.</summary>
internal sealed class MeterKeyConverter(MeterKeyProtector protector) : ValueConverter<MeterKey, byte[]>(
    key => protector.Protect(key.Value),
    stored => new MeterKey(protector.Unprotect(stored)));
