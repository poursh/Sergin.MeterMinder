using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards;

/// <summary>
/// A Goldcard data concentrator: named by its DCU number (a name as under Generic, never prefilled), signed in to with a
/// password, with no use for a system title. Of FID2's requests and objects it has the clock only.
/// </summary>
internal sealed class GoldcardDcuStandard : IDeviceStandard
{
    public DeviceStandardCode Code => DeviceStandardCode.GoldcardDcu;

    public string NameKey => "connector.device-standards.goldcard-dcu";

    public CosemCatalog Catalog { get; } =
        new(Fid2CosemCatalog.Instance.Entries.Where(entry => entry.ClassId == DeviceStandardRegistry.ClockClassId));

    public CosemObjectList Objects { get; } =
        new(Fid2CosemObjects.Instance.Objects.Where(item => item.ClassId == DeviceStandardRegistry.ClockClassId));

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
