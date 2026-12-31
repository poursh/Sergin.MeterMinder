using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data.CosemRequests;

/// <summary><see cref="ICosemValueProtector"/> over the key ring every host shares in <c>dc.data_protection_keys</c>.</summary>
internal sealed class CosemValueProtector(IDataProtectionProvider provider) : ICosemValueProtector
{
    public const string Purpose = "Sergin.DeviceCommunication.CosemValues";

    private readonly IDataProtector protector = provider.CreateProtector(Purpose);

    public string Protect(string text) => protector.Protect(text);

    public string? Unprotect(string protectedText)
    {
        try
        {
            return protector.Unprotect(protectedText);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
