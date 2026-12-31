using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>Finds and hides the secrets of a value by its shape.</summary>
public static class CosemShapeSecrets
{
    /// <summary>True when the shape has a secret at any depth.</summary>
    public static bool Has(CosemShape shape) => shape switch
    {
        CosemScalar scalar => scalar.Secret,
        CosemStructure structure => structure.Fields.Any(field => Has(field.Shape)),
        CosemList list => Has(list.Item),
        CosemDependent dependent => dependent.Cases.Values.Any(Has),
        CosemKeyed keyed => keyed.Items.Any(item => Has(item.Shape)),
        _ => false,
    };

    /// <summary>The shape of an attribute's value, when it has a secret; else null.</summary>
    /// <param name="objects">The objects of the device's standard.</param>
    /// <param name="obis">In the <c>A-B:C.D.E.F</c> form.</param>
    public static CosemShape? OfAttribute(CosemObjectList objects, ushort classId, string obis, byte index)
    {
        ArgumentNullException.ThrowIfNull(objects);

        return objects.Find(obis, classId)?.Attributes?.FirstOrDefault(attribute => attribute.Index == index)?.Shape is { } shape && Has(shape) ? shape : null;
    }

    /// <summary>
    /// The value with every secret replaced by <c>&lt;Hidden /&gt;</c>; a secret hidden before stays so. A value that does not fit
    /// the shape is an error, since a secret could then be anywhere in it: the caller must not show or store it.
    /// </summary>
    public static ErrorOr<string> Hide(CosemShape shape, string xml)
    {
        ErrorOr<XElement> hidden = HideElement(shape, xml);
        return hidden.IsError ? hidden.Errors : hidden.Value.ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>As <see cref="Hide"/>, not yet a text. The result fits the shape.</summary>
    internal static ErrorOr<XElement> HideElement(CosemShape shape, string xml)
    {
        ArgumentNullException.ThrowIfNull(shape);

        ErrorOr<XElement> parsed = CosemData.Parse(xml, "The value is not one XML element.");
        if (parsed.IsError)
        {
            return parsed;
        }

        return IsData(parsed.Value) && Hide(shape, parsed.Value) is { } hidden
            ? hidden
            : Error.Validation("Cosem.Value.Shape", "The value is not of the documented form.");
    }

    // Elements with a value or a count and nothing else: text, comments and other attributes could carry a secret.
    private static bool IsData(XElement root) => root.DescendantsAndSelf().All(element =>
        element.Nodes().All(node => node is XElement || node is XText text && string.IsNullOrWhiteSpace(text.Value))
        && element.Attributes().All(attribute => attribute.Name == AttributeOf(element)));

    private static string AttributeOf(XElement element) => element.Name.LocalName is "Array" or "Structure" ? "Qty" : "Value";

    // Null when the element does not fit the shape.
    private static XElement? Hide(CosemShape shape, XElement element) => shape switch
    {
        // Any one value, of whatever type the device chose: all of it goes. One with parts is another structure than the documented one.
        CosemScalar { Secret: true } => element.HasElements ? null : new XElement(CosemShapeElements.Hidden),
        CosemScalar scalar => CosemShapeReader.Fits(scalar, element) ? new XElement(element) : null,
        CosemStructure structure => HideStructure(structure, element),
        CosemList { AsStructure: true } list when element.Name.LocalName == "Structure" => Rebuild(element, item => Hide(list.Item, item)),
        CosemList { AsStructure: false } list when element.Name.LocalName == "Array" => Rebuild(element, item => Hide(list.Item, item)),
        CosemKeyed keyed when element.Name.LocalName == "Array" => Rebuild(element, item => HideKeyed(keyed, item)),
        CosemOpen => element.Name.LocalName == "Structure" && element.Elements().All(value => !value.HasElements && !IsHidden(value)) ? new XElement(element) : null,
        CosemEmptyArray => CosemShapeElements.IsEmpty(element) ? new XElement(element) : null,
        CosemNull => element.Name.LocalName == "None" ? new XElement(element) : null,
        _ => null,
    };

    private static XElement? HideStructure(CosemStructure structure, XElement element)
    {
        XElement[] parts = [.. element.Elements()];
        if (element.Name.LocalName != "Structure" || parts.Length != structure.Fields.Count)
        {
            return null;
        }

        int index = 0;
        return Rebuild(element, part => Resolve(structure, parts, index++) is { } shape ? Hide(shape, part) : null);
    }

    private static XElement? HideKeyed(CosemKeyed keyed, XElement element)
    {
        XElement[] parts = [.. element.Elements()];
        if (element.Name.LocalName != "Structure" || parts.Length != 2
            || keyed.Items.FirstOrDefault(item => item.Id == CosemShapeElements.Number(parts[0])) is not { } item)
        {
            return null;
        }

        // A device may name an id and leave its value empty.
        XElement? value = Hide(item.Shape, parts[1]) ?? (CosemShapeElements.IsEmpty(parts[1]) ? new XElement(parts[1]) : null);
        return value is null ? null : new XElement(element.Name, element.Attributes(), new XElement(parts[0]), value);
    }

    /// <summary>The shape of a part of a structure; null when it depends on a number that has no case.</summary>
    internal static CosemShape? Resolve(CosemStructure structure, IReadOnlyList<XElement> parts, int index)
    {
        if (structure.Fields[index].Shape is not CosemDependent dependent)
        {
            return structure.Fields[index].Shape;
        }

        for (int i = 0; i < index; i++)
        {
            if (structure.Fields[i].Key == dependent.FieldKey)
            {
                return CosemShapeElements.Number(parts[i]) is { } number ? dependent.Cases.GetValueOrDefault(number) : null;
            }
        }

        return null;
    }

    private static XElement? Rebuild(XElement element, Func<XElement, XElement?> hide)
    {
        var result = new XElement(element.Name, element.Attributes());
        foreach (XElement child in element.Elements())
        {
            if (hide(child) is not { } hidden)
            {
                return null;
            }

            result.Add(hidden);
        }

        return result;
    }

    private static bool IsHidden(XElement element) => element.Name.LocalName == CosemShapeElements.Hidden && !element.HasAttributes && !element.HasElements;
}
