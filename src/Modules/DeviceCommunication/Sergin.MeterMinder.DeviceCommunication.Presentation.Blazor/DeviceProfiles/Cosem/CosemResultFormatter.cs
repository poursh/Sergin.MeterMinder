using System.Globalization;
using System.Xml.Linq;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// Reads a meter's answer, the bare data element the Connector stores, for the catalog entry that asked:
/// <list type="bullet">
/// <item>the clock as the meter reports it, <c>yyyy-MM-dd HH:mm:ss</c> with its deviation and clock status, and the UTC time
/// beside it only when the deviation is specified (UTC = local + deviation, Blue Book sign);</item>
/// <item>the disconnect control's output state as Connected or Disconnected;</item>
/// <item>its control state as Disconnected, Connected or Ready for reconnection.</item>
/// </list>
/// Any other answer (a free-form request, or one that does not read as its entry expects) is shown as the meter sent it.
/// </summary>
internal static class CosemResultFormatter
{
    private const string DateTimeFormat = "yyyy-MM-dd HH:mm:ss";

    private static readonly IStringLocalizer defaults = new DefaultTexts();

    /// <summary>The answer in the texts' English defaults.</summary>
    public static string Format(string? catalogEntry, string resultXml) => Format(catalogEntry, resultXml, defaults);

    /// <summary>The answer in <paramref name="localizer"/>'s language.</summary>
    public static string Format(string? catalogEntry, string resultXml, IStringLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(resultXml);
        ArgumentNullException.ThrowIfNull(localizer);

        ErrorOr<XElement> parsed = CosemData.ParseSingle(resultXml);
        if (parsed.IsError)
        {
            return resultXml;
        }

        XElement data = parsed.Value;
        string? value = data.Attribute("Value")?.Value;

        string? shown = catalogEntry switch
        {
            "clock.time.get" => Clock(data.Name.LocalName, value, localizer),
            "disconnect.output-state.get" => OutputState(data.Name.LocalName, value, localizer),
            "disconnect.control-state.get" => ControlState(data.Name.LocalName, value, localizer),
            _ => null,
        };

        return shown ?? resultXml;
    }

    /// <summary>The deviation's sign and value, with a real minus sign: <c>−210</c>.</summary>
    public static string Deviation(int minutes) =>
        minutes < 0
            ? "−" + (-minutes).ToString(CultureInfo.InvariantCulture)
            : minutes.ToString(CultureInfo.InvariantCulture);

    /// <summary>The UTC offset a deviation means (UTC = local + deviation, so −210 is <c>+03:30</c>).</summary>
    public static string Offset(int deviationMinutes)
    {
        int offset = -deviationMinutes;
        var span = TimeSpan.FromMinutes(Math.Abs(offset));

        return string.Create(CultureInfo.InvariantCulture, $"{(offset < 0 ? '−' : '+')}{(int)span.TotalHours:00}:{span.Minutes:00}");
    }

    private static string? Clock(string element, string? value, IStringLocalizer localizer)
    {
        if (element != "OctetString" || !TryHex(value, out byte[] bytes))
        {
            return null;
        }

        ErrorOr<CosemDateTime> read = CosemDateTime.FromBytes(bytes);
        if (read.IsError)
        {
            return null;
        }

        CosemDateTime clock = read.Value;
        string time = clock.DateTime.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
        string status = string.Create(CultureInfo.InvariantCulture, $"0x{clock.ClockStatus:X2}");

        if (clock.DeviationMinutes is not { } deviation)
        {
            return localizer.Text(CosemUiTexts.ClockNotSpecified, new { Time = time, Status = status });
        }

        string shown = localizer.Text(CosemUiTexts.Clock, new { Time = time, Deviation = Deviation(deviation), Status = status });
        string utc = clock.ToUtc()!.Value.ToString(DateTimeFormat, CultureInfo.InvariantCulture);

        return localizer.Text(CosemUiTexts.ClockUtc, new { Clock = shown, Utc = utc });
    }

    // GXDLMS writes a Boolean as true/false.
    private static string? OutputState(string element, string? value, IStringLocalizer localizer)
    {
        if (element != "Boolean" || !bool.TryParse(value, out bool connected))
        {
            return null;
        }

        return localizer.Text(connected ? CosemUiTexts.Connected : CosemUiTexts.Disconnected);
    }

    // GXDLMS writes an Enum in hexadecimal. Blue Book class 70: 0 disconnected, 1 connected, 2 ready for reconnection.
    private static string? ControlState(string element, string? value, IStringLocalizer localizer)
    {
        if (element != "Enum" || !TryHex(value, out byte[] bytes) || bytes.Length != 1)
        {
            return null;
        }

        TextDefinition? state = bytes[0] switch
        {
            0 => CosemUiTexts.Disconnected,
            1 => CosemUiTexts.Connected,
            2 => CosemUiTexts.ReadyForReconnection,
            _ => null,
        };

        return state is null ? null : localizer.Text(state);
    }

    private static bool TryHex(string? value, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(value) || value.Length % 2 != 0)
        {
            return false;
        }

        try
        {
            bytes = Convert.FromHexString(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>A localizer that knows no translation, so every text is its declared English default.</summary>
    private sealed class DefaultTexts : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
