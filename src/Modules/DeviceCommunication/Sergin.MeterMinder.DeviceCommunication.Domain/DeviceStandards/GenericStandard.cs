using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;

/// <summary>Any name of 1 to 16 printable ASCII characters, and a system title entered by hand.</summary>
internal sealed class GenericStandard : IDeviceStandard
{
    public DeviceStandardCode Code => DeviceStandardCode.Generic;

    public string NameKey => "device-communication.device-standards.generic";

    public string? DescriptionKey => "device-communication.device-standards.generic-description";

    public string? LogicalNameHintKey => "device-communication.device-standards.generic-logical-name-hint";

    public CosemCatalog Catalog => CosemCatalog.Empty;

    public CosemObjectList Objects => CosemObjectList.Empty;

    public string FirmwareObis => "1-0:0.2.0.255";

    public DeviceSignIn SignIn => DeviceSignIn.Keys;

    public bool ForGatewaysOnly => false;

    public bool DerivesSystemTitle => false;

    public ErrorOr<LogicalDeviceName> ValidateName(string value)
    {
        if (value is { Length: >= LogicalDeviceName.MinLength and <= LogicalDeviceName.MaxLength }
            && !value.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return new LogicalDeviceName(value);
        }

        return Error.Validation(
            "LogicalDeviceName",
            "The name is not valid for this device standard.",
            ErrorText.Of(DeviceStandardErrorKeys.NameInvalid));
    }

    public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered)
        => entered is not null
            ? entered
            : Error.Validation(
                "SystemTitle",
                "A system title is required for this device standard.",
                ErrorText.Of(DeviceStandardErrorKeys.SystemTitleRequired));

    public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => null;
}
