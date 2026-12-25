using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.SharedKernel.Application.Localizations;

namespace Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers.DeviceModels;

/// <summary>
/// The texts of a manufacturer's device models, a category nested under <see cref="ManufacturerTexts"/>: the model
/// fields (a list column reads the field of its <c>DeviceModelListFields</c> id), its name, and the errors raised about a
/// model; the pages' and the list's texts are <c>DeviceModelUiTexts</c>, in the Blazor RCL. <see cref="NameInUse"/> is the text <c>Manufacturer.AddModel</c> and
/// <c>RenameModel</c> name through <c>ManufacturerErrorKeys.ModelNameInUse</c>.
/// </summary>
public static class DeviceModelTexts
{
    public static readonly TextCategory Category = ManufacturerTexts.Category.Child("DeviceModels");

    private static readonly TextCategory errors = Category.Child("Errors");

    public static readonly FieldText Name = Category.Field("Name", "Name");

    public static readonly FieldText ManufacturerName = Category.Field("ManufacturerName", "Manufacturer");

    public static readonly FieldText Kind = Category.Field(
        "Kind", "Type", hint: "The type cannot be changed later. To fix a wrong type, remove the model and add it again.");

    public static readonly EnumTexts<DeviceKind> KindValues = Category.Values(
        (DeviceKind.Meter, "Meter", null),
        (DeviceKind.Gateway, "Gateway/DCU", null));

    public static readonly TextDefinition Singular = Category.Text("Singular", "Device model");

    /// <summary><c>RemoveDeviceModelCommandValidator</c>: a device still uses the model.</summary>
    public static readonly TextDefinition InUse =
        errors.Text("InUse", "The model is still used by a device; delete those devices first.");

    /// <summary>The manufacturer already has a model of that name (<c>ManufacturerErrorKeys.ModelNameInUse</c>).</summary>
    public static readonly TextDefinition NameInUse = errors.Text("NameInUse", "'Name' is already in use.");
}
