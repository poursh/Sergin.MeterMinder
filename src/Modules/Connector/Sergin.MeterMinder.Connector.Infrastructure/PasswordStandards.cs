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
        .. DeviceStandards.All
            .Where(standard => standard.SignIn == DeviceSignIn.Password)
            .Select(standard => standard.Code.Value),
    ];
}
