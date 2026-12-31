using System.Text;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>
/// The password a device is signed in to with (LLS): 1 to 32 printable ASCII characters. Equal by value. It never prints, as
/// <see cref="DeviceKey"/>: neither <see cref="ToString"/> nor the constructor's exception carries it.
/// </summary>
public sealed record DevicePassword : IValueObject<string>
{
    public const int MaxLength = 32;

    /// <exception cref="ArgumentException">The value is not a valid password; the message does not repeat it.</exception>
    public DevicePassword(string value)
    {
        if (!IsValid(value))
        {
            throw new ArgumentException($"A device password is 1 to {MaxLength} printable ASCII characters.", nameof(value));
        }

        Value = value;
    }

    public string Value { get; }

    public static bool IsValid(string? value)
        => value is { Length: >= 1 and <= MaxLength } && !value.AsSpan().ContainsAnyExceptInRange(' ', '~');

    public override string ToString()
    {
        var builder = new StringBuilder("DevicePassword { ");
        PrintMembers(builder);
        return builder.Append(" }").ToString();
    }

    // The record's own printer, replaced as DeviceKey's is, and with the same two Sonar rules off for the compiler's shape.
#pragma warning disable S2325, S3241
    private bool PrintMembers(StringBuilder builder)
#pragma warning restore S2325, S3241
    {
        builder.Append("Value = [hidden]");
        return true;
    }
}
