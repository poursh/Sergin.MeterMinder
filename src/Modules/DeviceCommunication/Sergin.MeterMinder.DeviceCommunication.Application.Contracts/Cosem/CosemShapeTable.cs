namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>A value laid out for a person. Every row has one cell per header.</summary>
/// <param name="HeaderKeys">
/// The keys of the columns' texts. <see cref="CosemShapeTextKeys.ValueColumn"/> comes once for each value nobody named; the page numbers them.
/// </param>
/// <param name="Rows">The rows.</param>
public sealed record CosemShapeTable(IReadOnlyList<string> HeaderKeys, IReadOnlyList<IReadOnlyList<CosemCell>> Rows);

/// <summary>One value of a <see cref="CosemShapeTable"/>.</summary>
/// <param name="Text">What it shows, when it is a value.</param>
/// <param name="TextKey">The key of the text it shows, when it has a name.</param>
/// <param name="Hidden">True for a secret; the other two are then null.</param>
public sealed record CosemCell(string? Text, string? TextKey, bool Hidden);

/// <summary>The keys of the texts a <see cref="CosemShapeTable"/> uses on its own. The COSEM page declares them.</summary>
public static class CosemShapeTextKeys
{
    /// <summary>The device has no value here.</summary>
    public const string NotSet = "device-communication.device-profiles.cosem.not-set";

    /// <summary>In place of a secret.</summary>
    public const string Hidden = "device-communication.device-profiles.cosem.hidden";

    /// <summary>The header of a value nobody named.</summary>
    public const string ValueColumn = "device-communication.device-profiles.cosem.value-column";
}
