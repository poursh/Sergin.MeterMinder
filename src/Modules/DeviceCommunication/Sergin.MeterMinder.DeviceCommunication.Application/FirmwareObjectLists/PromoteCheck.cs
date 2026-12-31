using System.Linq.Expressions;
using FluentValidation;
using FluentValidation.Results;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Validation;
using Sergin.SharedKernel.Application.Validations;
using Sergin.SharedKernel.Domain.Localizations;

namespace Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;

/// <summary>
/// What the two commands that take a device's list share: the validator's rules (<see cref="Apply{T}"/>) and the handler's own
/// judgement (<see cref="ReadAsync"/>). The validator only advises: a Discover can land after it, so the handler judges again,
/// on the very read whose rows it stores.
/// </summary>
internal sealed class PromoteCheck(
    IDeviceRepository copy,
    IDeviceProfileRepository profiles,
    IDeviceObjectListReader reader,
    DeviceProfileScopeCheck scope)
{
    /// <summary>The device expects another firmware version than the one whose list would be written.</summary>
    internal const string FirmwareNotExpected = nameof(FirmwareNotExpected);

    /// <summary>
    /// Adds the device's rules to <paramref name="validator"/>, each stopping the rest (its class cascade must be Stop): its
    /// profile is live and in the caller's reach, the caller may read devices on the current scope, and its list may become
    /// <paramref name="firmware"/>'s. Call it after the rules on both ids being given and on the firmware being a live copy.
    /// </summary>
    public void Apply<T>(
        AbstractValidator<T> validator, Func<T, FirmwareVersionReference> firmware, Expression<Func<T, DeviceProfileId>> device)
    {
        ArgumentNullException.ThrowIfNull(validator);

        validator.RuleFor(device).MustExistIn(scope.IsInReachAsync, DeviceProfileTexts.Singular);

        validator.RuleFor(device)
            .Must(_ => !scope.DeviceManagementUnavailable)
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemDeviceManagementUnavailable));

        // The scope DM's read just reached the device through.
        validator.RuleFor(device)
            .MustAsync(async (_, cancellationToken) => await scope.HoldsOnCurrentScopeAsync(DeviceProfilePermissions.Read, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.ProfileNotPermittedOnScope.Detail))
            .OverridePropertyName(DeviceProfileErrorCodes.NotPermittedOnScope);

        validator.RuleFor(device).CustomAsync(async (id, context, cancellationToken) =>
        {
            (Refusal? refusal, _) = await JudgeAsync(firmware(context.InstanceToValidate), id, cancellationToken);

            if (refusal is not null)
            {
                context.AddFailure(new ValidationFailure(refusal.Code, refusal.Message(ValidationTexts.Template(refusal.Text))));
            }
        });
    }

    /// <summary>The device's list, read once and judged on that read; the refusal when it may not become <paramref name="firmware"/>'s.</summary>
    public async Task<ErrorOr<PromotableList>> ReadAsync(
        FirmwareVersionReference firmware, DeviceProfileId device, CancellationToken cancellationToken)
    {
        (Refusal? refusal, PromotableList? list) = await JudgeAsync(firmware, device, cancellationToken);

        if (refusal is not null)
        {
            return refusal.ToError();
        }

        return list is null ? Error.NotFound() : list;
    }

    // The profile and the firmware's copy may be the ones the validator loaded (one tracked instance a request). That cannot let
    // another build's rows in: the rows bring their own stamp, which must equal the reported text, which must equal the version.
    // Neither a refusal nor a list: the profile is not live.
    private async Task<(Refusal? Refusal, PromotableList? List)> JudgeAsync(
        FirmwareVersionReference firmware, DeviceProfileId device, CancellationToken cancellationToken)
    {
        if (await profiles.GetAsync(device, cancellationToken) is not { } profile)
        {
            return (null, null);
        }

        if (profile.ExpectedFirmwareId is { } expected && expected != firmware)
        {
            return (new Refusal(FirmwareNotExpected, FirmwareObjectListTexts.FirmwareNotExpected, []), null);
        }

        string? version = profile.ExpectedFirmwareId is { } id && await copy.GetFirmwareAsync(id, cancellationToken) is { RemovedAtUtc: null } live
            ? live.Version
            : null;
        DeviceObjectList list = await reader.GetAsync(device, cancellationToken);
        PromoteBlock block = PromoteRule.Evaluate(version, profile.ReportedFirmware, list.ReadAtUtc, list.Firmware);

        if (block != PromoteBlock.None || list.ReadAtUtc is not { } readAtUtc)
        {
            return (RefusalOf(block, version, profile.ReportedFirmware), null);
        }

        // A device the copy lacks shows DM's id as text, as in the device profile list.
        string deviceText = (await copy.GetDeviceAsync(profile.DeviceId, cancellationToken))?.DeviceIdText ?? profile.DeviceId.Value.ToString();

        return (null, new PromotableList(new PromotedFrom(profile.Id, deviceText, readAtUtc), list.Objects));
    }

    private static Refusal RefusalOf(PromoteBlock block, string? version, string? reported) => block switch
    {
        PromoteBlock.NoExpectedFirmware => new(nameof(PromoteBlock.NoExpectedFirmware), FirmwareObjectListTexts.NoExpectedFirmware, []),
        PromoteBlock.FirmwareNotReported => new(nameof(PromoteBlock.FirmwareNotReported), FirmwareObjectListTexts.FirmwareNotReported, []),
        PromoteBlock.FirmwareDiffers => new(
            nameof(PromoteBlock.FirmwareDiffers),
            FirmwareObjectListTexts.FirmwareDiffers,
            new(StringComparer.Ordinal) { ["Reported"] = reported, ["Expected"] = version }),
        PromoteBlock.NotDiscovered => new(nameof(PromoteBlock.NotDiscovered), FirmwareObjectListTexts.NotDiscovered, []),
        PromoteBlock.DiscoveredUnderOther => new(nameof(PromoteBlock.DiscoveredUnderOther), FirmwareObjectListTexts.DiscoveredUnderOther, []),
        _ => throw new ArgumentOutOfRangeException(nameof(block), block, null),
    };

    /// <summary>A refusal: its code, its text and the values the text's placeholders take.</summary>
    private sealed record Refusal(string Code, TextDefinition Text, Dictionary<string, object?> Arguments)
    {
        /// <summary><paramref name="template"/>, the text in the caller's culture, with its placeholders filled.</summary>
        public string Message(string template) =>
            Arguments.Aggregate(template, (text, argument) => text.Replace($"{{{argument.Key}}}", argument.Value?.ToString(), StringComparison.Ordinal));

        public Error ToError() => Error.Validation(Code, Message(Text.Default), ErrorText.Of(Text.Key.Value, Arguments));
    }
}

/// <summary>A device's list that may become its firmware's: where it comes from, and its rows.</summary>
internal sealed record PromotableList(PromotedFrom From, IReadOnlyList<CosemObjectRow> Objects);
