using System.Globalization;

namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>An OBIS code: six groups of 0..255.</summary>
public static class Obis
{
    /// <summary>Reads <c>A-B:C.D.E.F</c>, <c>A-B:C.D.E*F</c> or <c>A.B.C.D.E.F</c>.</summary>
    public static ErrorOr<byte[]> Parse(string text)
    {
        string[] groups = (text ?? string.Empty).Trim().Split('-', ':', '.', '*');
        if (groups.Length != 6)
        {
            return Error.Validation("Cosem.Obis.Groups", "An OBIS code has six groups, like 1-0:1.8.0.255.");
        }

        byte[] bytes = new byte[6];
        for (int i = 0; i < groups.Length; i++)
        {
            if (!byte.TryParse(groups[i], NumberStyles.None, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return Error.Validation("Cosem.Obis.Group", "Each OBIS group is a number from 0 to 255.");
            }
        }

        return bytes;
    }

    /// <summary>The code as <c>A-B:C.D.E.F</c>.</summary>
    public static string Format(byte[] obis)
    {
        ArgumentNullException.ThrowIfNull(obis);
        return string.Create(CultureInfo.InvariantCulture, $"{obis[0]}-{obis[1]}:{obis[2]}.{obis[3]}.{obis[4]}.{obis[5]}");
    }
}
