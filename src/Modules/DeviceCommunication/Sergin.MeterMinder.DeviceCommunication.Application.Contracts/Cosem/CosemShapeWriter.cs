using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>
/// Writes an entered value as the data element its shape describes. The value is JSON: a text for one value (a choice by its
/// number), an object by field key for a structure, an array for a list, an object by id for a keyed value.
/// </summary>
public static class CosemShapeWriter
{
    /// <summary>The path of an error of the whole value.</summary>
    public const string RootPath = "$";

    /// <summary>
    /// The data element, or every error found. The code of an error is the path of what is wrong, for example
    /// <c>[1].secret.0</c>. No error quotes the value: it may be a secret.
    /// </summary>
    public static ErrorOr<string> ToXml(CosemShape shape, JsonNode? value)
    {
        ArgumentNullException.ThrowIfNull(shape);

        var errors = new List<Error>();
        XElement? written = Write(shape, value, string.Empty, errors);

        return written is null || errors.Count > 0 ? errors : written.ToString(SaveOptions.DisableFormatting);
    }

    // Null when the value has an error, which is then in errors.
    private static XElement? Write(CosemShape shape, JsonNode? value, string path, List<Error> errors) => shape switch
    {
        CosemScalar scalar => WriteScalar(scalar, value, path, errors),
        CosemStructure structure => WriteStructure(structure, value, path, errors),
        CosemList list => WriteList(list, value, path, errors),
        CosemKeyed keyed => WriteKeyed(keyed, value, path, errors),
        CosemEmptyArray when value is null => Collection("Array", []),
        CosemNull when value is null => new XElement("None"),
        CosemEmptyArray or CosemNull => Fail(errors, path, "This takes no value."),
        _ => Fail(errors, path, "This value cannot be entered."),
    };

    private static XElement? WriteStructure(CosemStructure structure, JsonNode? value, string path, List<Error> errors)
    {
        if (Members(value, path, structure.Fields.Select(field => field.Key), errors) is not { } members)
        {
            return null;
        }

        var parts = new List<XElement>();
        var numbers = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (CosemField field in structure.Fields)
        {
            string fieldPath = Join(path, field.Key);
            CosemShape shape = field.Shape;
            if (shape is CosemDependent dependent)
            {
                if (!numbers.TryGetValue(dependent.FieldKey, out long number))
                {
                    // The field it depends on has the error.
                    continue;
                }

                if (!dependent.Cases.TryGetValue(number, out CosemShape? found))
                {
                    Fail(errors, fieldPath, "No value goes with this choice.");
                    continue;
                }

                shape = found;
            }

            if (Write(shape, members[field.Key], fieldPath, errors) is { } part)
            {
                parts.Add(part);
                if (shape is CosemScalar && CosemShapeElements.Number(part) is { } number)
                {
                    numbers[field.Key] = number;
                }
            }
        }

        return Collection("Structure", parts);
    }

    private static XElement? WriteList(CosemList list, JsonNode? value, string path, List<Error> errors)
    {
        // A device that deletes could take an empty list for all, and one that keeps a list would empty it.
        if (value is not JsonArray { Count: > 0 } items)
        {
            return Fail(errors, path, "Enter at least one item.");
        }

        var parts = new List<XElement>();
        for (int i = 0; i < items.Count; i++)
        {
            if (Write(list.Item, items[i], string.Create(CultureInfo.InvariantCulture, $"{path}[{i}]"), errors) is { } part)
            {
                parts.Add(part);
            }
        }

        return Collection(list.AsStructure ? "Structure" : "Array", parts);
    }

    private static XElement? WriteKeyed(CosemKeyed keyed, JsonNode? value, string path, List<Error> errors)
    {
        if (Members(value, path, keyed.Items.Select(item => Key(item.Id)), errors) is not { } members)
        {
            return null;
        }

        var parts = new List<XElement>();
        foreach (CosemKeyedItem item in keyed.Items)
        {
            JsonNode? entered = members[Key(item.Id)];
            bool empty = entered is null || Text(entered) is { Length: 0 };
            if (empty && !item.Required)
            {
                continue;
            }

            string itemPath = Join(path, Key(item.Id));
            if (empty)
            {
                Fail(errors, itemPath, "Enter a value.");
                continue;
            }

            if (Write(item.Shape, entered, itemPath, errors) is { } part)
            {
                parts.Add(Collection("Structure", [CosemShapeElements.Scalar("Enum", item.Id.ToString("X2", CultureInfo.InvariantCulture)), part]));
            }
        }

        return Collection("Array", parts);
    }

    private static XElement? WriteScalar(CosemScalar scalar, JsonNode? value, string path, List<Error> errors)
    {
        // An absent value is not an empty one: it must not clear a setting.
        if (value is null || Text(value) is not { } text)
        {
            return Fail(errors, path, "Enter one value.");
        }

        if (CosemTypedValue.IsSupported(scalar.DataType))
        {
            return WriteNumber(scalar, text, path, errors);
        }

        if (!CosemShapeElements.IsText(scalar.DataType))
        {
            return Fail(errors, path, "This value cannot be entered.");
        }

        return WriteText(scalar, text, path, errors);
    }

    private static XElement? WriteNumber(CosemScalar scalar, string text, string path, List<Error> errors)
    {
        ErrorOr<string> written = CosemTypedValue.ToXml(scalar.DataType, text);
        if (written.IsError)
        {
            return Fail(errors, path, written.FirstError.Description);
        }

        var element = XElement.Parse(written.Value);
        if (CosemShapeElements.Number(element) is not { } number)
        {
            return element;
        }

        if (scalar.Choices is { } choices && choices.All(choice => choice.Value != number))
        {
            return Fail(errors, path, "Choose one of the listed values.");
        }

        return number < scalar.Min || number > scalar.Max
            ? Fail(errors, path, string.Create(CultureInfo.InvariantCulture, $"Enter a number {Limits(scalar.Min, scalar.Max)}."))
            : element;
    }

    private static XElement? WriteText(CosemScalar scalar, string text, string path, List<Error> errors)
    {
        string? wrong = scalar.Form switch
        {
            CosemTextForm.Hex => text.Length % 2 == 0 && text.All(char.IsAsciiHexDigit) ? null : "Enter bytes as pairs of hexadecimal digits.",
            CosemTextForm.Utf8 => IsPlainText(text) ? null : "Enter a text without control characters.",
            CosemTextForm.HttpUrl => IsHttpUrl(text) ? null : "Enter an address that starts with http:// or https://.",
            _ => text.All(c => c is >= ' ' and <= '~') ? null : "Enter Latin letters, digits and signs only.",
        };
        if (wrong is not null)
        {
            return Fail(errors, path, wrong);
        }

        bool hex = scalar.Form == CosemTextForm.Hex;
        int length = hex ? text.Length / 2 : text.Length;
        if (length < scalar.MinLength || length > scalar.MaxLength)
        {
            string unit = hex ? "bytes" : "characters";
            return Fail(errors, path, string.Create(CultureInfo.InvariantCulture, $"The length must be {Limits(scalar.MinLength, scalar.MaxLength)} {unit}."));
        }

        string element = CosemShapeElements.ElementOf(scalar.DataType)!;
        if (element != CosemShapeElements.OctetString)
        {
            return CosemShapeElements.Scalar(element, text);
        }

        return CosemShapeElements.Scalar(element, hex ? text.ToUpperInvariant() : Convert.ToHexString(Encoding.UTF8.GetBytes(text)));
    }

    // The members of an entered object; null, with an error, when it is no object or has a member the shape does not know.
    private static JsonObject? Members(JsonNode? value, string path, IEnumerable<string> known, List<Error> errors)
    {
        if (value is not JsonObject members)
        {
            Fail(errors, path, "Enter each value by its name.");
            return null;
        }

        if (members.Select(member => member.Key).Except(known, StringComparer.Ordinal).Any())
        {
            Fail(errors, path, "The value has an unknown part.");
            return null;
        }

        return members;
    }

    private static string? Text(JsonNode value)
        => value is JsonValue single && single.GetValueKind() == JsonValueKind.String ? single.GetValue<string>() : null;

    private static bool IsPlainText(string text)
    {
        try
        {
            // Refuses a half of a surrogate pair too.
            XmlConvert.VerifyXmlChars(text);
        }
        catch (XmlException)
        {
            return false;
        }

        return !text.Any(char.IsControl);
    }

    private static bool IsHttpUrl(string text)
        => text.All(c => c is > ' ' and <= '~')
            && Uri.TryCreate(text, UriKind.Absolute, out Uri? url)
            && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            && url.Host.Length > 0;

    private static string Limits(long? min, long? max) => (min, max) switch
    {
        ({ } least, { } most) when least == most => string.Create(CultureInfo.InvariantCulture, $"exactly {least}"),
        ({ } least, { } most) => string.Create(CultureInfo.InvariantCulture, $"from {least} to {most}"),
        ({ } least, null) => string.Create(CultureInfo.InvariantCulture, $"at least {least}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"at most {max}"),
    };

    private static XElement Collection(string name, List<XElement> items)
        => new(name, new XAttribute("Qty", items.Count.ToString("X2", CultureInfo.InvariantCulture)), items);

    private static string Key(long id) => id.ToString(CultureInfo.InvariantCulture);

    private static string Join(string path, string key) => path.Length == 0 ? key : $"{path}.{key}";

    private static XElement? Fail(List<Error> errors, string path, string message)
    {
        errors.Add(Error.Validation(path.Length == 0 ? RootPath : path, message));
        return null;
    }
}
