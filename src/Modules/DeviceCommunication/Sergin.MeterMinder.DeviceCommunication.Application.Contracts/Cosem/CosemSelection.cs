namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>
/// The part of a profile generic buffer to read: a date range or an entry range. Exactly one pair is set.
/// </summary>
/// <param name="FromUtc">The first date-time of a range read, UTC.</param>
/// <param name="ToUtc">The last date-time of a range read, UTC.</param>
/// <param name="FromEntry">The first entry of an entry read, 1-based.</param>
/// <param name="ToEntry">The last entry of an entry read.</param>
public sealed record CosemSelection(DateTime? FromUtc, DateTime? ToUtc, uint? FromEntry, uint? ToEntry)
{
    /// <summary>True for a date range, false for an entry range.</summary>
    public bool IsRange => FromUtc is not null;

    public static CosemSelection ByRange(DateTime fromUtc, DateTime toUtc) => new(fromUtc, toUtc, null, null);

    public static CosemSelection ByEntry(uint from, uint to) => new(null, null, from, to);
}
