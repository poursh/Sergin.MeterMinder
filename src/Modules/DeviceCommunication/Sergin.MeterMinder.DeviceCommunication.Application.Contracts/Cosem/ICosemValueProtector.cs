namespace Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;

/// <summary>
/// Protects a COSEM value that holds a secret on its way from the page to the Connector: a task's command and a queued request
/// are stored, so the value is in clear only where it is entered, checked and sent.
/// </summary>
public interface ICosemValueProtector
{
    string Protect(string text);

    /// <summary>The text again; null when it was not protected here or with another key ring.</summary>
    string? Unprotect(string protectedText);
}
