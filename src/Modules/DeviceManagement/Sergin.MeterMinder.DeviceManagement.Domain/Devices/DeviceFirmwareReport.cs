namespace Sergin.MeterMinder.DeviceManagement.Domain.Devices;

/// <summary>
/// The firmware a meter last reported, as DeviceManagement keeps it. A plain row, not part of the <see cref="Device"/>
/// aggregate: a meter's report must not bump the device's row version or audit, or an operator's save made a moment after
/// would be refused. Reports arrive unordered, so the row keeps when the text was read and takes only a newer read.
/// </summary>
public sealed class DeviceFirmwareReport
{
    public const int MaxFirmwareLength = 100;

    private DeviceFirmwareReport() { }

    public DeviceIntenralId DeviceId { get; private set; } = null!;

    public string Firmware { get; private set; } = string.Empty;

    public DateTime ReadAtUtc { get; private set; }

    public DateTime SourceOccurredAtUtc { get; private set; }

    public static DeviceFirmwareReport Record(DeviceIntenralId deviceId, string firmware, DateTime readAtUtc, DateTime occurredOnUtc)
        => new()
        {
            DeviceId = deviceId,
            Firmware = Trim(firmware),
            ReadAtUtc = SourceTime.Of(readAtUtc),
            SourceOccurredAtUtc = SourceTime.Of(occurredOnUtc),
        };

    /// <summary>Takes the report when it was read after the stored one (or at the same time, but sent later); returns whether it did.</summary>
    public bool Apply(string firmware, DateTime readAtUtc, DateTime occurredOnUtc)
    {
        DateTime read = SourceTime.Of(readAtUtc);
        DateTime occurred = SourceTime.Of(occurredOnUtc);

        if (read < ReadAtUtc || read == ReadAtUtc && occurred <= SourceOccurredAtUtc)
        {
            return false;
        }

        Firmware = Trim(firmware);
        ReadAtUtc = read;
        SourceOccurredAtUtc = occurred;

        return true;
    }

    private static string Trim(string firmware)
        => firmware.Length <= MaxFirmwareLength ? firmware : firmware[..MaxFirmwareLength];
}
