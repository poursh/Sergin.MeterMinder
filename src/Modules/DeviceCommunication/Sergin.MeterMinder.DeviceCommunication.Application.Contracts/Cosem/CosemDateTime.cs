using System.Buffers.Binary;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>
/// A COSEM date-time (12 bytes): year (2, big-endian), month, day, day of week (1 Monday to 7 Sunday), hour, minute,
/// second, hundredths, deviation (2, minutes, big-endian, UTC = local + deviation; 0x8000 when not specified), clock status.
/// </summary>
/// <param name="DateTime">The clock's own local time, as written on the wire.</param>
/// <param name="DeviationMinutes">Minutes to add to the local time to get UTC. Null is 0x8000, not specified.</param>
/// <param name="ClockStatus">The clock status byte.</param>
public readonly record struct CosemDateTime(DateTime DateTime, short? DeviationMinutes, byte ClockStatus)
{
    private const int Length = 12;
    private const short NotSpecified = short.MinValue;
    private const short MinDeviation = -720;
    private const short MaxDeviation = 840;

    /// <summary>The HES's time: UTC, deviation 0, clock status 0x00.</summary>
    public static CosemDateTime UtcNow(DateTime utc) => new(utc, 0, 0x00);

    /// <summary>
    /// <paramref name="utc"/> as a meter's own local time: deviation and clock status not specified (<c>0x8000</c>, <c>0xFF</c>).
    /// IDIS makes every meter take this form; one with a deviation is optional.
    /// </summary>
    public static CosemDateTime LocalAt(DateTime utc, TimeZoneInfo zone) =>
        new(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone), null, 0xFF);

    /// <summary>The 12 wire bytes. Hundredths are written as 0x00.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The deviation is outside -720..+840 and not null.</exception>
    public byte[] ToBytes()
    {
        if (DeviationMinutes is < MinDeviation or > MaxDeviation)
        {
            throw new ArgumentOutOfRangeException(nameof(DeviationMinutes), DeviationMinutes, "The deviation must be -720..+840 minutes, or null for not specified.");
        }

        byte[] bytes = new byte[Length];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)DateTime.Year);
        bytes[2] = (byte)DateTime.Month;
        bytes[3] = (byte)DateTime.Day;
        bytes[4] = DateTime.DayOfWeek == DayOfWeek.Sunday ? (byte)7 : (byte)DateTime.DayOfWeek;
        bytes[5] = (byte)DateTime.Hour;
        bytes[6] = (byte)DateTime.Minute;
        bytes[7] = (byte)DateTime.Second;
        bytes[8] = 0x00;
        BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(9), DeviationMinutes ?? NotSpecified);
        bytes[11] = ClockStatus;
        return bytes;
    }

    /// <summary>Reads 12 wire bytes. An unspecified year, month or day, or a value out of range, is refused.</summary>
    public static ErrorOr<CosemDateTime> FromBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            return Error.Validation("Cosem.DateTime.Length", $"A COSEM date-time is {Length} bytes, not {bytes.Length}.");
        }

        int year = BinaryPrimitives.ReadUInt16BigEndian(bytes);
        int hundredths = bytes[8] is >= 0 and <= 99 ? bytes[8] : 0;
        bool valid = year is >= 1 and <= 9999
            && bytes[2] is >= 1 and <= 12
            && bytes[3] >= 1
            && bytes[3] <= DateTime.DaysInMonth(year, bytes[2])
            && bytes[5] <= 23
            && bytes[6] <= 59
            && bytes[7] <= 59;
        if (!valid)
        {
            return Error.Validation("Cosem.DateTime.Invalid", "The COSEM date-time has an unspecified or out-of-range date or time.");
        }

        short deviation = BinaryPrimitives.ReadInt16BigEndian(bytes[9..]);
        if (deviation != NotSpecified && deviation is < MinDeviation or > MaxDeviation)
        {
            return Error.Validation("Cosem.DateTime.Deviation", "The deviation must be -720..+840 minutes, or not specified.");
        }

        DateTime local = new DateTime(year, bytes[2], bytes[3], bytes[5], bytes[6], bytes[7], DateTimeKind.Unspecified).AddMilliseconds(hundredths * 10);
        return new CosemDateTime(local, deviation == NotSpecified ? null : deviation, bytes[11]);
    }

    /// <summary>The UTC time (local plus deviation), or null when the deviation is not specified.</summary>
    public DateTime? ToUtc() => DeviationMinutes is { } deviation
        ? DateTime.SpecifyKind(DateTime.AddMinutes(deviation), DateTimeKind.Utc)
        : null;
}
