namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;

/// <summary>The COSEM interface classes the Connector knows, by class id and, where the versions differ, by version (Blue Book Ed. 12.1).</summary>
public static class CosemInterfaceClasses
{
    private const string OctetString = "octet-string";
    private const string DoubleLongUnsigned = "double-long-unsigned";
    private const string Choice = "CHOICE";
    private const string Structure = "structure";
    private const string Array = "array";
    private const string Enum = "enum";

    private const string LongUnsigned = "long-unsigned";
    private const string Unsigned = "unsigned";

    private static readonly Dictionary<(ushort ClassId, byte? Version), CosemInterfaceClass> ById = Build();

    public static IReadOnlyList<CosemInterfaceClass> All { get; } = [.. ById.Values];

    /// <summary>The class whose rows serve every version; null for one listed by version.</summary>
    public static CosemInterfaceClass? Find(ushort classId) => ById.GetValueOrDefault((classId, null));

    /// <summary>The class in that version. Null when the table lists other versions only: their names could be wrong for this one.</summary>
    public static CosemInterfaceClass? Find(ushort classId, byte version) => ById.GetValueOrDefault((classId, version)) ?? Find(classId);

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

    private static Dictionary<(ushort ClassId, byte? Version), CosemInterfaceClass> Build()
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
            new(17, "sap-assignment",
                [Ln(), new(2, "SAP_assignment_list", Array, true)],
                [new(1, "connect_logical_device", NeedsData: true)],
                Version: 0),
            new(40, "push-setup",
                [
                    Ln(),
                    new(2, "push_object_list", Array, true),
                    new(3, "send_destination_and_method", Structure, true),
                    new(4, "communication_window", Array, true),
                    new(5, "randomisation_start_interval", LongUnsigned, true),
                    new(6, "number_of_retries", Unsigned, true),
                    new(7, "repetition_delay", LongUnsigned, true),
                ],
                [new(1, "push")],
                Version: 0),
            new(41, "tcp-udp-setup",
                [
                    Ln(),
                    new(2, "TCP-UDP_port", LongUnsigned, true),
                    new(3, "IP_reference", OctetString, true),
                    new(4, "MSS", LongUnsigned, true),
                    new(5, "nb_of_sim_conn", Unsigned, true),
                    new(6, "inactivity_time_out", LongUnsigned, true),
                ],
                [],
                Version: 0),
            new(42, "ipv4-setup",
                [
                    Ln(),
                    new(2, "DL_reference", OctetString, true),
                    new(3, "IP_address", DoubleLongUnsigned, false),
                    new(4, "multicast_IP_address", Array, false),
                    new(5, "IP_options", Array, false),
                    new(6, "subnet_mask", DoubleLongUnsigned, false),
                    new(7, "gateway_IP_address", DoubleLongUnsigned, false),
                    new(8, "use_DHCP_flag", "boolean", true),
                    new(9, "primary_DNS_address", DoubleLongUnsigned, false),
                    new(10, "secondary_DNS_address", DoubleLongUnsigned, false),
                ],
                [
                    new(1, "add_mc_IP_address", NeedsData: true),
                    new(2, "delete_mc_IP_address", NeedsData: true),
                    new(3, "get_nbof_mc_IP_addresses", NeedsData: true),
                ],
                Version: 0),
            new(64, "security-setup",
                SecuritySetup(),
                [new(1, "security_activate", NeedsData: true), new(2, "global_key_transfer", NeedsData: true)],
                Version: 0),
            new(64, "security-setup",
                [.. SecuritySetup(), new(6, "certificates", Array, false)],
                [
                    new(1, "security_activate", NeedsData: true),
                    new(2, "key_transfer", NeedsData: true),
                    new(3, "key_agreement", NeedsData: true),
                    new(4, "generate_key_pair", NeedsData: true),
                    new(5, "generate_certificate_request", NeedsData: true),
                    new(6, "import_certificate", NeedsData: true),
                    new(7, "export_certificate", NeedsData: true),
                    new(8, "remove_certificate", NeedsData: true),
                ],
                Version: 1),
        ];

        return classes.ToDictionary(c => (c.ClassId, c.Version));
    }

    // What both versions share. The policy is a list of values in version 0 and a bit mask in version 1.
    private static CosemAttributeDefinition[] SecuritySetup() =>
    [
        Ln(),
        new(2, "security_policy", Enum, true),
        new(3, "security_suite", Enum, true),
        new(4, "client_system_title", OctetString, false),
        new(5, "server_system_title", OctetString, true),
    ];

    private static CosemAttributeDefinition Ln() => new(1, "logical_name", OctetString, true);
}
