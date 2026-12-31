using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// Edits a value by its shape: a field for one value (a select when its numbers have names, a password field for a secret), the
/// fields of a structure, a block per item of a list, and one text area for a list of plain values. It makes the JSON
/// <see cref="CosemShapeWriter"/> takes. What was typed in a part goes when that part changes its shape, so a secret does not
/// outlive the choice it was typed for. An untouched field is no value, which is not the same as an empty one.
/// </summary>
public sealed partial class CosemShapeEditor
{
    private const string FieldPrefix = "value";

    // The text area keeps blank lines and spaces while the person types; the value does not have them.
    private string? lines;

    [Parameter]
    [EditorRequired]
    public CosemShape Shape { get; set; } = default!;

    /// <summary>The value so far, as <see cref="Start"/> makes it at first. It is changed in place.</summary>
    [Parameter]
    public JsonNode? Value { get; set; }

    [Parameter]
    public EventCallback<JsonNode?> ValueChanged { get; set; }

    /// <summary>The name of the value; null for one whose parts have names of their own.</summary>
    [Parameter]
    public TextDefinition? LabelText { get; set; }

    /// <summary>What names the value when <see cref="LabelText"/> is not declared: its key.</summary>
    [Parameter]
    public string? LabelKey { get; set; }

    /// <summary>Where the value stands in the whole one, as the writer names it; empty for the whole.</summary>
    [Parameter]
    public string Path { get; set; } = string.Empty;

    /// <summary>The paths of what is wrong in the whole value (<see cref="ErrorsOf"/>).</summary>
    [Parameter]
    public IReadOnlySet<string> Errors { get; set; } = new HashSet<string>();

    /// <summary>The texts the shape names by key.</summary>
    [Parameter]
    public CosemNames Names { get; set; } = CosemNames.BuiltIn;

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private string Field => FieldOf(Path);

    private string? LabelTextShown => LabelText is { } label ? Localizer.Text(label) : LabelKey;

    private string? Text => Value is JsonValue value ? value.GetValue<string>() : null;

    private JsonArray Items => Value as JsonArray ?? [];

    // An empty field is not marked: the person has not come to it yet, and Send stays disabled.
    private bool Wrong => Text is { Length: > 0 } && Errors.Contains(Path.Length == 0 ? CosemShapeWriter.RootPath : Path);

    // The first wrong line, counted with the blank ones.
    private int? WrongLine
    {
        get
        {
            int item = 0;
            string[] all = (lines ?? string.Empty).Split('\n');
            for (int i = 0; i < all.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(all[i]) && Errors.Contains(ItemPath(item++)))
                {
                    return i + 1;
                }
            }

            return null;
        }
    }

    /// <summary>What the editor starts from: nothing for one value, a structure without values, a list of such with one item.</summary>
    public static JsonNode? Start(CosemShape shape) => shape switch
    {
        CosemStructure or CosemKeyed => new JsonObject(),
        CosemList { Item: not CosemScalar } list => new JsonArray(Start(list.Item)),
        _ => null,
    };

    /// <summary>The paths of what is wrong in <paramref name="value"/>; empty when it can be sent.</summary>
    public static IReadOnlySet<string> ErrorsOf(CosemShape shape, JsonNode? value)
    {
        ErrorOr<string> written = CosemShapeWriter.ToXml(shape, value);

        return written.IsError ? written.Errors.Select(error => error.Code).ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
    }

    private static string FieldOf(string path) => path.Length == 0 || path[0] == '[' ? FieldPrefix + path : $"{FieldPrefix}.{path}";

    private static string ValueOf(CosemChoice choice) => choice.Value.ToString(CultureInfo.InvariantCulture);

    private static string KeyOf(CosemKeyedItem item) => item.Id.ToString(CultureInfo.InvariantCulture);

    private static bool Drawn(CosemShape shape) => shape is CosemScalar or CosemStructure or CosemKeyed or CosemList;

    private string PathOf(string key) => Path.Length == 0 ? key : $"{Path}.{key}";

    private string ItemPath(int index) => string.Create(CultureInfo.InvariantCulture, $"{Path}[{index}]");

    // The item itself, so a removed row takes its own fields with it.
    private object KeyOf(int index) => Items[index] ?? (object)index;

    private string TextOf(string key) => Names.Text(key) is { } text ? Localizer.Text(text) : key;

    private string ChoiceText(IReadOnlyList<CosemChoice> choices, string? value) =>
        choices.FirstOrDefault(choice => ValueOf(choice) == value) is { } chosen ? TextOf(chosen.LabelKey) : string.Empty;

    private JsonNode? Member(string key) => (Value as JsonObject)?[key];

    // A part whose shape depends on another has none until that one is chosen.
    private CosemShape? ShapeOf(CosemField field)
    {
        if (field.Shape is not CosemDependent dependent)
        {
            return field.Shape;
        }

        return Member(dependent.FieldKey) is JsonValue value && long.TryParse(value.GetValue<string>(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long number)
            ? dependent.Cases.GetValueOrDefault(number)
            : null;
    }

    private string? LimitsOf(CosemScalar scalar) => scalar switch
    {
        { Min: { } min, Max: { } max } => Localizer.Text(CosemUiTexts.NumberLimits, new { Min = min, Max = max }),
        { Form: CosemTextForm.HttpUrl } => Localizer.Text(CosemUiTexts.UrlLimits),
        { Form: CosemTextForm.Hex, MaxLength: { } bytes } when bytes == scalar.MinLength => Localizer.Text(CosemUiTexts.HexLimits, new { Digits = bytes * 2 }),
        { MaxLength: { } most, Form: not CosemTextForm.Hex } => Localizer.Text(CosemUiTexts.TextLimits, new { Min = scalar.MinLength, Max = most }),
        _ => null,
    };

    private string? LineErrorText(CosemScalar line) => WrongLine is { } wrong
        ? string.Join(' ', new[] { Localizer.Text(CosemUiTexts.LineInvalid, new { Line = wrong }), LimitsOf(line) }.OfType<string>())
        : null;

    private Task SetTextAsync(string? text) => ChangeAsync(JsonValue.Create(text ?? string.Empty));

    private Task SetLinesAsync(string? text)
    {
        lines = text;
        string[] entered = [.. (text ?? string.Empty).Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0)];

        return ChangeAsync(new JsonArray([.. entered.Select(line => (JsonNode?)JsonValue.Create(line))]));
    }

    private Task SetFieldAsync(CosemStructure structure, string key, JsonNode? value)
    {
        JsonObject members = Value as JsonObject ?? [];
        Put(members, key, value);

        foreach (CosemField field in structure.Fields.Where(field => field.Shape is CosemDependent dependent && dependent.FieldKey == key))
        {
            members.Remove(field.Key);
            if (ShapeOf(field) is { } shape && Start(shape) is { } start)
            {
                members[field.Key] = start;
            }
        }

        return ChangeAsync(members);
    }

    // An optional value that is empty again is left out.
    private Task SetItemAsync(CosemKeyedItem item, JsonNode? value)
    {
        JsonObject members = Value as JsonObject ?? [];
        Put(members, KeyOf(item), value is JsonValue single && single.GetValue<string>().Length == 0 ? null : value);

        return ChangeAsync(members);
    }

    private Task AddRowAsync(CosemList list)
    {
        JsonArray items = Items;
        items.Add(Start(list.Item));

        return ChangeAsync(items);
    }

    private Task RemoveRowAsync(int index)
    {
        JsonArray items = Items;
        items.RemoveAt(index);

        return ChangeAsync(items);
    }

    private Task SetRowAsync(int index, JsonNode? value)
    {
        JsonArray items = Items;
        if (!ReferenceEquals(items[index], value))
        {
            items[index] = value;
        }

        return ChangeAsync(items);
    }

    // A node has one parent, so one that is there already is not put there again.
    private static void Put(JsonObject members, string key, JsonNode? value)
    {
        if (value is null)
        {
            members.Remove(key);
        }
        else if (!ReferenceEquals(members[key], value))
        {
            members[key] = value;
        }
    }

    private Task ChangeAsync(JsonNode? value) => ValueChanged.InvokeAsync(value);
}
