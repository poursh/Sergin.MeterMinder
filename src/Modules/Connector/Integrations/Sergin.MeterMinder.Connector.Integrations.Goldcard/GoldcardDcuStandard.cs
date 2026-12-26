using ErrorOr;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Integrations.Goldcard;

/// <summary>
/// A Goldcard data concentrator: named by its DCU number (a name as under Generic, never prefilled), signed in to with a
/// password, with no use for a system title. It offers the clock only.
/// </summary>
public sealed class GoldcardDcuStandard : IDeviceStandard
{
    public static DeviceStandardCode StandardCode { get; } = new("goldcard-dcu");

    public DeviceStandardCode Code => StandardCode;

    public string NameKey => GoldcardTexts.DcuName.Key.Value;

    public string? DescriptionKey => GoldcardTexts.DcuDescription.Key.Value;

    public string? LogicalNameHintKey => GoldcardTexts.DcuLogicalNameHint.Key.Value;

    public CosemCatalog Catalog { get; } =
        new([ClockCosem.TimeGet, ClockCosem.TimeSetNow, ClockCosem.TimeSet, ClockCosem.TimeZoneSet]);

    public CosemObjectList Objects { get; } = new([ClockCosem.Clock]);

    public string FirmwareObis => "0-0:96.1.9.255";

    public DeviceSignIn SignIn => DeviceSignIn.Password;

    public bool ForGatewaysOnly => true;

    public bool DerivesSystemTitle => false;

    public ErrorOr<LogicalDeviceName> ValidateName(string value) => DeviceStandardRegistry.Generic.ValidateName(value);

    // Readiness never asks this standard for a title; one entered by hand is kept, as under Generic.
    public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered)
        => DeviceStandardRegistry.Generic.SystemTitleFor(name, entered);

    public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => null;
}
