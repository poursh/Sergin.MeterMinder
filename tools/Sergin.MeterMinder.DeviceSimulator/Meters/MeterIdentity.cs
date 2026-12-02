using System.Globalization;
using System.Text;

namespace Sergin.MeterMinder.DeviceSimulator.Meters;

/// <summary>
/// Who a simulated meter is, and the FID2 identifiers derived from it: the logical device name (§4.2),
/// the system title (§4.1) and the device IDs (§4.3).
/// </summary>
public sealed record MeterIdentity
{
    public const uint MaxSerial = 99_999_999;

    public MeterIdentity(string manufacturer, int manufacturerNumber, MeterType type, byte functionType, int productionYear, uint serial)
    {
        ArgumentNullException.ThrowIfNull(manufacturer);

        if (manufacturer.Length != 3 || !manufacturer.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentOutOfRangeException(nameof(manufacturer), manufacturer, "The manufacturer must be three upper-case ASCII letters.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(manufacturerNumber);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(manufacturerNumber, 99);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(functionType, (byte)15);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(serial, MaxSerial);

        Manufacturer = manufacturer;
        ManufacturerNumber = manufacturerNumber;
        Type = type;
        FunctionType = functionType;
        ProductionYear = productionYear;
        Serial = serial;
    }

    public string Manufacturer { get; }
    public int ManufacturerNumber { get; }
    public MeterType Type { get; }
    public byte FunctionType { get; }
    public int ProductionYear { get; }
    public uint Serial { get; }

    /// <summary>Manufacturer (3) + device type (3) + function type (2) + serial (8), e.g. FAR0010712345678.</summary>
    public string LogicalDeviceName => string.Create(CultureInfo.InvariantCulture, $"{Manufacturer}{(int)Type:D3}{FunctionType:D2}{Serial:D8}");

    /// <summary>Device ID 1: the serial number, eight ASCII digits.</summary>
    public string SerialNumber => Serial.ToString("D8", CultureInfo.InvariantCulture);

    /// <summary>Device ID 7: manufacturer number (2) + device type (2) + production year (2) + serial (8).</summary>
    public string UtilityDeviceId => string.Create(CultureInfo.InvariantCulture, $"{ManufacturerNumber:D2}{(int)Type:D2}{ProductionYear % 100:D2}{Serial:D8}");

    /// <summary>Manufacturer (3 bytes ASCII), device type (1 byte), function type (4 bits), serial (28 bits).</summary>
    public byte[] SystemTitle
    {
        get
        {
            byte[] title = new byte[8];
            Encoding.ASCII.GetBytes(Manufacturer, title);
            title[3] = (byte)Type;
            title[4] = (byte)((FunctionType << 4) | (int)(Serial >> 24));
            title[5] = (byte)(Serial >> 16);
            title[6] = (byte)(Serial >> 8);
            title[7] = (byte)Serial;

            return title;
        }
    }
}
