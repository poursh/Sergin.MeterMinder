using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;

/// <summary>Why a device's discovered objects may not become its firmware's list; the first that holds, in this order.</summary>
public enum PromoteBlock
{
    /// <summary>Nothing blocks it.</summary>
    None,

    /// <summary>The device expects no firmware, or the copy of the one it expects is missing or removed.</summary>
    NoExpectedFirmware,

    /// <summary>The meter never reported its firmware.</summary>
    FirmwareNotReported,

    /// <summary>The meter reports another firmware than the expected one.</summary>
    FirmwareDiffers,

    /// <summary>The meter's object list was never read successfully.</summary>
    NotDiscovered,

    /// <summary>The object list was read under another firmware than the reported one, or under one nobody knows.</summary>
    DiscoveredUnderOther,
}

/// <summary>
/// Whether a device's object list may become its firmware's: only when the meter runs the expected firmware and listed the
/// objects under it, so a list never describes another build. The one place this is decided.
/// </summary>
public static class PromoteRule
{
    /// <param name="expectedVersion">The version text of the expected firmware's live copy, padded or not; null when there is none.</param>
    /// <param name="reportedFirmware">What the meter last reported; null until it did.</param>
    /// <param name="readAtUtc">When its object list was last read successfully; null when it never was.</param>
    /// <param name="readFirmware">The firmware that read ran under; null when it was not known.</param>
    public static PromoteBlock Evaluate(string? expectedVersion, string? reportedFirmware, DateTime? readAtUtc, string? readFirmware)
    {
        if (expectedVersion is null)
        {
            return PromoteBlock.NoExpectedFirmware;
        }

        if (reportedFirmware is null)
        {
            return PromoteBlock.FirmwareNotReported;
        }

        // The reported text was trimmed when it was stored; the version is as it was typed.
        if (DeviceProfile.TrimFirmware(expectedVersion) != reportedFirmware)
        {
            return PromoteBlock.FirmwareDiffers;
        }

        if (readAtUtc is null)
        {
            return PromoteBlock.NotDiscovered;
        }

        return readFirmware == reportedFirmware ? PromoteBlock.None : PromoteBlock.DiscoveredUnderOther;
    }
}
