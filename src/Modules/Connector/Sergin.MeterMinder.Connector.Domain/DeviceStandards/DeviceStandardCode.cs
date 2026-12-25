namespace Sergin.MeterMinder.Connector.Domain.DeviceStandards;

/// <summary>The device standards a meter or a model can follow. Stored as <c>generic</c>, <c>fid2</c> or <c>goldcard-dcu</c> (see <see cref="DeviceStandardCodeText"/>).</summary>
public enum DeviceStandardCode
{
    Generic,
    Fid2,
    GoldcardDcu,
}

/// <summary>The stored text of a <see cref="DeviceStandardCode"/>; an unknown stored text is an error, never Generic.</summary>
public static class DeviceStandardCodeText
{
    private const string GenericText = "generic";
    private const string Fid2Text = "fid2";
    private const string GoldcardDcuText = "goldcard-dcu";

    public static string Of(DeviceStandardCode code) => code switch
    {
        DeviceStandardCode.Generic => GenericText,
        DeviceStandardCode.Fid2 => Fid2Text,
        DeviceStandardCode.GoldcardDcu => GoldcardDcuText,
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown device standard code."),
    };

    /// <exception cref="InvalidOperationException">The text is not a stored device standard code.</exception>
    public static DeviceStandardCode Parse(string stored) => stored switch
    {
        GenericText => DeviceStandardCode.Generic,
        Fid2Text => DeviceStandardCode.Fid2,
        GoldcardDcuText => DeviceStandardCode.GoldcardDcu,
        _ => throw new InvalidOperationException($"Unknown device standard code '{stored}'."),
    };
}
