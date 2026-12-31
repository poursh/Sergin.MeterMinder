using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

/// <summary>The rules the firmware object list commands share. Like every repository rule, the firmware check is advisory.</summary>
internal static class FirmwareObjectListRules
{
    internal const int MaxClassId = ushort.MaxValue;

    internal const int MaxVersion = byte.MaxValue;

    /// <summary>The version must be a live copy of one of DeviceManagement's: known, and not removed.</summary>
    internal static IRuleBuilderOptions<T, FirmwareVersionReference> MustBeLiveFirmware<T>(
        this IRuleBuilder<T, FirmwareVersionReference> ruleBuilder, IDeviceRepository copy)
        => ruleBuilder
            .MustAsync(async (id, cancellationToken) => await copy.GetFirmwareAsync(id, cancellationToken) is { RemovedAtUtc: null })
            .WithMessage(_ => ValidationTexts.Template(FirmwareObjectListTexts.FirmwareNotLive));

    /// <summary>Six groups of 0 to 255, in any spelling <see cref="Obis.Parse"/> reads.</summary>
    internal static IRuleBuilderOptions<T, string> MustBeObis<T>(this IRuleBuilder<T, string> ruleBuilder)
        => ruleBuilder
            .Must(text => !Obis.Parse(text).IsError)
            .WithMessage(_ => ValidationTexts.Template(FirmwareObjectListTexts.ObisInvalid));

    internal static IRuleBuilderOptions<T, int> MustBeClassId<T>(this IRuleBuilder<T, int> ruleBuilder)
        => ruleBuilder.InclusiveBetween(0, MaxClassId);

    internal static IRuleBuilderOptions<T, int> MustBeObjectVersion<T>(this IRuleBuilder<T, int> ruleBuilder)
        => ruleBuilder.InclusiveBetween(0, MaxVersion);

    /// <summary>
    /// The one place that says when a command's own fields are well formed. A lookup runs only under it, so a repository is never
    /// asked while a format or bounds rule of the same command fails and every field error shows at once.
    /// </summary>
    internal static bool IsWellFormed(int classId, string obis, int version)
        => IsWellFormed(classId, obis) && version is >= 0 and <= MaxVersion;

    /// <summary>The same for a command with no version of its own.</summary>
    internal static bool IsWellFormed(int classId, string obis)
        => classId is >= 0 and <= MaxClassId && !Obis.Parse(obis).IsError;

    /// <summary>The row a command's class id, OBIS spelling and version name, with the OBIS in its one stored spelling.</summary>
    internal static ErrorOr<CosemObjectRow> RowOf(int classId, string obis, int version)
    {
        ErrorOr<byte[]> parsed = Obis.Parse(obis);

        return parsed.IsError ? parsed.Errors : new CosemObjectRow((ushort)classId, Obis.Format(parsed.Value), (byte)version);
    }
}
