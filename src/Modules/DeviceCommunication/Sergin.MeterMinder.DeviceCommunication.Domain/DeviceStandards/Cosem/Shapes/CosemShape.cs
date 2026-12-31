using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

/// <summary>
/// What a COSEM value is made of. From it alone the value is entered, checked, written, read as a table and freed of its
/// secrets, so a device standard adds a value without code of its own. Texts go by key: the domain cannot see <c>TextDefinition</c>.
/// </summary>
public abstract record CosemShape : IValueObject;

/// <summary>One value.</summary>
/// <param name="DataType">The Blue Book data type, for example <c>visible-string</c> or <c>long-unsigned</c>.</param>
/// <param name="Form">How a text is entered and shown; a number ignores it.</param>
/// <param name="MinLength">The least length of an entered text: bytes for <see cref="CosemTextForm.Hex"/>, else characters.</param>
/// <param name="MaxLength">The greatest length of an entered text; null for no limit.</param>
/// <param name="Min">The least number that may be entered; null for the type's own.</param>
/// <param name="Max">The greatest number that may be entered; null for the type's own.</param>
/// <param name="Choices">The named numbers; only these may be entered. Null when any number may be.</param>
/// <param name="OtherKey">The key of the text a read number shows as when no choice names it; null to show the number.</param>
/// <param name="Secret">True for a value that is never shown, and never stored in clear.</param>
public sealed record CosemScalar(
    string DataType,
    CosemTextForm Form = CosemTextForm.Ascii,
    int MinLength = 0,
    int? MaxLength = null,
    long? Min = null,
    long? Max = null,
    IReadOnlyList<CosemChoice>? Choices = null,
    string? OtherKey = null,
    bool Secret = false) : CosemShape;

/// <summary>How the text of a <see cref="CosemScalar"/> is entered and shown.</summary>
public enum CosemTextForm
{
    /// <summary>Printable ASCII.</summary>
    Ascii,

    /// <summary>Any text without control characters.</summary>
    Utf8,

    /// <summary>Bytes as hexadecimal digits.</summary>
    Hex,

    /// <summary>An <c>http://</c> or <c>https://</c> address in ASCII.</summary>
    HttpUrl,
}

/// <summary>A number with a name.</summary>
public sealed record CosemChoice(long Value, string LabelKey) : IValueObject;

/// <summary>A part of a <see cref="CosemStructure"/>.</summary>
/// <param name="Key">Its name in the entered value.</param>
/// <param name="LabelKey">The key of the text that names it to a person.</param>
/// <param name="Shape">What it is made of.</param>
public sealed record CosemField(string Key, string LabelKey, CosemShape Shape) : IValueObject;

/// <summary>A fixed number of parts, in order.</summary>
public sealed record CosemStructure(IReadOnlyList<CosemField> Fields) : CosemShape;

/// <summary>Any number of one item; an entered one has at least one.</summary>
/// <param name="Item">What each item is made of.</param>
/// <param name="AsStructure">True to write the items as a structure in place of an array.</param>
public sealed record CosemList(CosemShape Item, bool AsStructure = false) : CosemShape;

/// <summary>A part whose shape follows from the number in an earlier part of the same structure.</summary>
/// <param name="FieldKey">The key of that earlier part.</param>
/// <param name="Cases">The shape for each number.</param>
public sealed record CosemDependent(string FieldKey, IReadOnlyDictionary<long, CosemShape> Cases) : CosemShape;

/// <summary>An array of { enum id, value }, each id at most once. It is written in the order of <paramref name="Items"/> and read in any.</summary>
public sealed record CosemKeyed(IReadOnlyList<CosemKeyedItem> Items) : CosemShape;

/// <summary>A value of a <see cref="CosemKeyed"/>.</summary>
/// <param name="Id">The number that names it to the device, and in the entered value.</param>
/// <param name="LabelKey">The key of the text that names it to a person.</param>
/// <param name="Shape">What it is made of.</param>
/// <param name="Required">True when it must be entered. A device may leave out or empty any.</param>
public sealed record CosemKeyedItem(long Id, string LabelKey, CosemShape Shape, bool Required) : IValueObject;

/// <summary>A structure of any values, for answers only: nobody documented what they mean.</summary>
public sealed record CosemOpen : CosemShape;

/// <summary>An array without items.</summary>
public sealed record CosemEmptyArray : CosemShape;

/// <summary>The value null-data.</summary>
public sealed record CosemNull : CosemShape;
