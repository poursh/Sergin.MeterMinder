using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Infrastructure;

/// <summary>
/// The standards that sign in with a password (<see cref="IDeviceStandard.SignIn"/>), for SQL that reads a stored standard:
/// <c>p.standard = ANY(@PasswordStandards)</c>.
/// </summary>
internal static class PasswordStandards
{
    public static string[] Codes { get; } =
    [
        .. Enum.GetValues<DeviceStandardCode>()
            .Where(code => DeviceStandards.Get(code).SignIn == DeviceSignIn.Password)
            .Select(DeviceStandardCodeText.Of),
    ];
}
