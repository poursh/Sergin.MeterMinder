using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;

/// <summary>
/// The one readiness rule of a device profile, in C# only (never repeated in SQL): the first check the profile fails is its
/// pending reason. In order: a name; a name valid for the standard; under a deriving standard, a derived title no other live
/// profile holds, else an entered title; the three effective keys (own, else the model's default); for a meter under a gateway,
/// its address there. Two cases ask for less after the name: a standard that signs in with a password needs only the effective
/// password, and a meter under a gateway that signs in for it needs only its address there.
/// </summary>
public static class DeviceProfileReadiness
{
    /// <param name="derivedTitleHeldByOther">Under a deriving standard, whether another live profile holds the title the
    /// name derives; the caller asks the repository, since the rule itself reads nothing.</param>
    /// <param name="gatewaySignsIn">Whether the gateway the meter is under signs in with a password, and so for the meter too.</param>
    public static DeviceProfileReadinessResult Evaluate(
        DeviceProfile profile, DeviceModelProfile? model, IDeviceStandard standard, bool derivedTitleHeldByOther, bool gatewaySignsIn = false)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(standard);

        // Under a deriving standard the title follows from a valid name only; under Generic it is whatever was entered.
        SystemTitle? untouched = standard.DerivesSystemTitle ? null : profile.SystemTitle;

        if (profile.LogicalDeviceName is not { } name)
        {
            return Pending(DeviceProfilePendingReason.NoName, untouched);
        }

        if (standard.ValidateName(name.Value).IsError)
        {
            return Pending(DeviceProfilePendingReason.NameInvalidForStandard, untouched);
        }

        if (standard.SignIn == DeviceSignIn.Password)
        {
            return profile.EffectivePassword(model) is null
                ? Pending(DeviceProfilePendingReason.PasswordMissing, untouched)
                : Ready(untouched);
        }

        if (gatewaySignsIn && profile.GatewayDeviceId is not null)
        {
            // No push of the meter's own is ever looked up, so a title another profile holds is no reason to wait.
            SystemTitle? settled = standard.DerivesSystemTitle && !derivedTitleHeldByOther
                ? standard.SystemTitleFor(name, null).Value
                : untouched;

            return profile.GatewayPhysicalAddress is null
                ? Pending(DeviceProfilePendingReason.NoGatewayAddress, settled)
                : Ready(settled);
        }

        SystemTitle title;

        if (standard.DerivesSystemTitle)
        {
            if (derivedTitleHeldByOther)
            {
                return Pending(DeviceProfilePendingReason.SystemTitleInUse, null);
            }

            title = standard.SystemTitleFor(name, null).Value;
        }
        else if (profile.SystemTitle is { } entered)
        {
            title = entered;
        }
        else
        {
            return Pending(DeviceProfilePendingReason.NoSystemTitle, null);
        }

        if (profile.EffectiveKey(DeviceKeyKind.Encryption, model) is null
            || profile.EffectiveKey(DeviceKeyKind.Authentication, model) is null
            || profile.EffectiveKey(DeviceKeyKind.Master, model) is null)
        {
            return Pending(DeviceProfilePendingReason.KeyMissing, title);
        }

        if (profile.GatewayDeviceId is not null && profile.GatewayPhysicalAddress is null)
        {
            return Pending(DeviceProfilePendingReason.NoGatewayAddress, title);
        }

        return Ready(title);
    }

    private static DeviceProfileReadinessResult Ready(SystemTitle? title) => new(DeviceProfileStatus.Ready, null, title);

    private static DeviceProfileReadinessResult Pending(DeviceProfilePendingReason reason, SystemTitle? title)
        => new(DeviceProfileStatus.Pending, reason, title);
}

/// <summary>What <see cref="DeviceProfileReadiness"/> found: the status, why it is Pending, and the title it settled.</summary>
public sealed record DeviceProfileReadinessResult(DeviceProfileStatus Status, DeviceProfilePendingReason? Reason, SystemTitle? SystemTitle)
    : IValueObject;
