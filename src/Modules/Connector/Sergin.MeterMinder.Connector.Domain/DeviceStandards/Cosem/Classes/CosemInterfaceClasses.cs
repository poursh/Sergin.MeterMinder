namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem.Classes;

/// <summary>The COSEM interface classes the Connector knows, by class id.</summary>
public static class CosemInterfaceClasses
{
    private const string OctetString = "octet-string";
    private const string DoubleLongUnsigned = "double-long-unsigned";
    private const string Choice = "CHOICE";
    private const string Structure = "structure";
    private const string Array = "array";
    private const string Enum = "enum";

    private static readonly Dictionary<ushort, CosemInterfaceClass> ById = Build();

    public static IReadOnlyList<CosemInterfaceClass> All { get; } = [.. ById.Values];

    public static CosemInterfaceClass? Find(ushort classId) => ById.GetValueOrDefault(classId);

    /// <summary>True when the attribute is known and a plain Get of it is refused.</summary>
    public static bool NeedsSelectiveAccess(ushort classId, byte index) =>
        Find(classId)?.Attributes.Any(a => a.Index == index && a.NeedsSelectiveAccess) == true;

    /// <summary>
    /// A class the table does not know: attributes 1 to <paramref name="attributeCount"/> without names or types, no methods.
    /// Without any attribute right (count 0) it is attribute 2 alone, the value in every Blue Book class that has one.
    /// </summary>
    /// <param name="classId">The COSEM interface class id.</param>
    /// <param name="attributeCount">How many attributes the association's object list granted.</param>
    public static CosemInterfaceClass Fallback(ushort classId, byte attributeCount)
    {
        CosemAttributeDefinition[] attributes = attributeCount == 0
            ? [new(2, string.Empty, string.Empty, false)]
            : [.. Enumerable.Range(1, attributeCount).Select(i => new CosemAttributeDefinition((byte)i, string.Empty, string.Empty, false))];

        return new CosemInterfaceClass(classId, "unknown", attributes, []);
    }

    private static Dictionary<ushort, CosemInterfaceClass> Build()
    {
        CosemInterfaceClass[] classes =
        [
            new(1, "data",
                [Ln(), new(2, "value", Choice, false)],
                []),
            new(3, "register",
                [Ln(), new(2, "value", Choice, false), new(3, "scaler_unit", "scal_unit_type", true)],
                [new(1, "reset")]),
            new(7, "profile-generic",
                [
                    Ln(),
                    new(2, "buffer", Array, false, NeedsSelectiveAccess: true),
                    new(3, "capture_objects", Array, true),
                    new(4, "capture_period", DoubleLongUnsigned, true),
                    new(5, "sort_method", Enum, true),
                    new(6, "sort_object", Structure, true),
                    new(7, "entries_in_use", DoubleLongUnsigned, false),
                    new(8, "profile_entries", DoubleLongUnsigned, true),
                ],
                [new(1, "reset"), new(2, "capture")]),
            new(8, "clock",
                [
                    Ln(),
                    new(2, "time", OctetString, false),
                    new(3, "time_zone", "long", true),
                    new(4, "status", "unsigned", false),
                    new(5, "daylight_savings_begin", OctetString, true),
                    new(6, "daylight_savings_end", OctetString, true),
                    new(7, "daylight_savings_deviation", "integer", true),
                    new(8, "daylight_savings_enabled", "boolean", true),
                    new(9, "clock_base", Enum, true),
                ],
                [
                    new(1, "adjust_to_quarter"),
                    new(2, "adjust_to_measuring_period"),
                    new(3, "adjust_to_minute"),
                    new(4, "adjust_to_preset_time"),
                    new(5, "preset_adjusting_time"),
                    new(6, "shift_time"),
                ]),
            new(15, "association-ln",
                [
                    Ln(),
                    new(2, "object_list", Array, true),
                    new(3, "associated_partners_id", Structure, true),
                    new(4, "application_context_name", OctetString, true),
                    new(5, "xDLMS_context_info", Structure, true),
                    new(6, "authentication_mechanism_name", OctetString, true),
                    new(7, "secret", OctetString, true),
                    new(8, "association_status", Enum, false),
                    new(9, "security_setup_reference", OctetString, true),
                    new(10, "user_list", Array, true),
                    new(11, "current_user", Structure, false),
                ],
                [
                    new(1, "reply_to_HLS_authentication"),
                    new(2, "change_HLS_secret"),
                    new(3, "add_object"),
                    new(4, "remove_object"),
                    new(5, "add_user"),
                    new(6, "remove_user"),
                ]),
            new(70, "disconnect-control",
                [
                    Ln(),
                    new(2, "output_state", "boolean", false),
                    new(3, "control_state", Enum, false),
                    new(4, "control_mode", Enum, true),
                ],
                [new(1, "remote_disconnect"), new(2, "remote_reconnect")]),
        ];

        return classes.ToDictionary(c => c.ClassId);
    }

    private static CosemAttributeDefinition Ln() => new(1, "logical_name", OctetString, true);
}
