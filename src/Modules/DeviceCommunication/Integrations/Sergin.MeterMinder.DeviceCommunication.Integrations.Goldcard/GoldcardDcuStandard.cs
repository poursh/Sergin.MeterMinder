using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;

/// <summary>
/// A Goldcard data concentrator: named by its DCU number (a name as under Generic, never prefilled), signed in to with a
/// password, with no use for a system title. Its COSEM objects are <see cref="GoldcardCosem"/>'s.
/// </summary>
public sealed class GoldcardDcuStandard : IDeviceStandard
{
    internal const string FirmwareVersionObis = "0-0:96.1.9.255";

    public static DeviceStandardCode StandardCode { get; } = new("goldcard-dcu");

    public DeviceStandardCode Code => StandardCode;

    public string NameKey => GoldcardTexts.DcuName.Key.Value;

    public string? DescriptionKey => GoldcardTexts.DcuDescription.Key.Value;

    public string? LogicalNameHintKey => GoldcardTexts.DcuLogicalNameHint.Key.Value;

    public CosemCatalog Catalog => GoldcardCosem.Catalog;

    public CosemObjectList Objects => GoldcardCosem.Objects;

    public IReadOnlyDictionary<ushort, string> ClassNameKeys => GoldcardCosem.ClassNameKeys;

    public string FirmwareObis => FirmwareVersionObis;

    public DeviceSignIn SignIn => DeviceSignIn.Password;

    public bool ForGatewaysOnly => true;

    public bool DerivesSystemTitle => false;

    public ErrorOr<LogicalDeviceName> ValidateName(string value) => DeviceStandardRegistry.Generic.ValidateName(value);

    // Readiness never asks this standard for a title; one entered by hand is kept, as under Generic.
    public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered)
        => DeviceStandardRegistry.Generic.SystemTitleFor(name, entered);

    public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => null;
}
