using System.Globalization;
using System.Text;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;

/// <summary>
/// FAHAM FID2: the name is three upper-case letters (the manufacturer flag), the device type (three digits, up to 255),
/// the function type (two digits, up to 15) and the serial number (eight digits) (§4.2); the system title follows from it
/// (§4.1): the flag in ASCII, the device type, the function type in the high nibble of byte 4 with serial bits 24-27 in its
/// low nibble, and the low 24 bits of the serial.
/// </summary>
public sealed class Fid2Standard : IDeviceStandard
{
    private const int NameLength = 16;

    public static DeviceStandardCode StandardCode { get; } = new("fid2");

    public DeviceStandardCode Code => StandardCode;

    public string NameKey => Fid2Texts.Name.Key.Value;

    public string? DescriptionKey => Fid2Texts.Description.Key.Value;

    public string? LogicalNameHintKey => Fid2Texts.LogicalNameHint.Key.Value;

    public CosemCatalog Catalog => Fid2CosemCatalog.Instance;

    public CosemObjectList Objects => Fid2CosemObjects.Instance;

    public string FirmwareObis => "1-0:0.2.0.255";

    public DeviceSignIn SignIn => DeviceSignIn.Keys;

    public bool ForGatewaysOnly => false;

    public bool DerivesSystemTitle => true;

    public static bool IsFid2Name(string? value)
    {
        if (value is not { Length: NameLength }
            || value.AsSpan(0, 3).ContainsAnyExceptInRange('A', 'Z')
            || value.AsSpan(3).ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        return int.Parse(value.AsSpan(3, 3), NumberStyles.None, CultureInfo.InvariantCulture) <= byte.MaxValue
            && int.Parse(value.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture) <= 0x0F;
    }

    /// <exception cref="ArgumentException">The name is not an FID2 logical device name.</exception>
    public static SystemTitle Derive(LogicalDeviceName name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!IsFid2Name(name.Value))
        {
            throw new ArgumentException("The name is not an FID2 logical device name.", nameof(name));
        }

        string text = name.Value;
        byte deviceType = byte.Parse(text.AsSpan(3, 3), NumberStyles.None, CultureInfo.InvariantCulture);
        byte functionType = byte.Parse(text.AsSpan(6, 2), NumberStyles.None, CultureInfo.InvariantCulture);
        uint serial = uint.Parse(text.AsSpan(8, 8), NumberStyles.None, CultureInfo.InvariantCulture);

        byte[] title = new byte[SystemTitle.Length];
        Encoding.ASCII.GetBytes(text.AsSpan(0, 3), title);
        title[3] = deviceType;
        title[4] = (byte)(((uint)functionType << 4) | ((serial >> 24) & 0x0F));
        title[5] = (byte)(serial >> 16);
        title[6] = (byte)(serial >> 8);
        title[7] = (byte)serial;

        return new SystemTitle(title);
    }

    public ErrorOr<LogicalDeviceName> ValidateName(string value)
        => IsFid2Name(value)
            ? new LogicalDeviceName(value)
            : Error.Validation(
                "LogicalDeviceName",
                "The name is not valid for this device standard.",
                ErrorText.Of(DeviceStandardErrorKeys.NameInvalid));

    public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered) => Derive(name);

    public LogicalDeviceName? NameFromDeviceId(string deviceIdText)
        => IsFid2Name(deviceIdText) ? new LogicalDeviceName(deviceIdText) : null;
}
