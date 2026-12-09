using Microsoft.AspNetCore.DataProtection;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.DeviceProfiles;

/// <summary>
/// Protects device keys at rest with ASP.NET Core Data Protection, purpose <see cref="Purpose"/>. The key ring lives in
/// <c>cn.data_protection_keys</c> under the application name every host shares, so a key one host stored, another host
/// reads. <see cref="Converters.DeviceKeyConverter"/> is the one caller: keys are protected on write and unprotected on
/// read by EF, and raw SQL never selects the key columns.
/// </summary>
internal sealed class DeviceKeyProtector(IDataProtectionProvider provider)
{
    public const string Purpose = "Sergin.Connector.MeterKeys";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public byte[] Protect(byte[] key) => protector.Protect(key);

    /// <exception cref="System.Security.Cryptography.CryptographicException">The bytes were not protected with this key ring.</exception>
    public byte[] Unprotect(byte[] protectedKey) => protector.Unprotect(protectedKey);
}
