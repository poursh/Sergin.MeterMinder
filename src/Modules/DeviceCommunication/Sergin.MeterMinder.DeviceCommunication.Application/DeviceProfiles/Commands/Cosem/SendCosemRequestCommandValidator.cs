using FluentValidation;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Localizations.Validation;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

// The shared COSEM rules (CosemRequestCheck), with a well-formed request: class id 1-65535, an OBIS code of six groups, an
// index of at least 1, and a value that is one GXDLMS data element of at most MaxValueXmlLength characters, required for Set,
// optional for Action, refused for Get. No catalog: free-form reaches any object, so any
// standard takes it, save a write of a secret: the task would store it in clear.
internal sealed class SendCosemRequestCommandValidator : AbstractValidator<SendCosemRequestCommand>
{
    /// <summary>
    /// 4096 characters: an octet string of about 2000 bytes in Gurux XML, far above any single-block value a meter takes, and
    /// small enough that the stored value and the parse stay cheap.
    /// </summary>
    internal const int MaxValueXmlLength = 4096;

    public SendCosemRequestCommandValidator(CosemRequestCheck check) => check.Apply(
        this,
        DeviceProfilePermissions.CosemFreeForm,
        shape: () =>
        {
            RuleFor(x => x.Operation).IsInEnum();

            RuleFor(x => x.ClassId).GreaterThan((ushort)0);

            RuleFor(x => x.Obis)
                .Must(obis => !string.IsNullOrWhiteSpace(obis) && !Obis.Parse(obis).IsError)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemObisFormat));

            RuleFor(x => x.Index).GreaterThan((byte)0);

            RuleFor(x => x.ValueXml)
                .Empty()
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueRefusedForGet))
                .When(x => x.Operation == CosemOperation.Get);

            RuleFor(x => x.ValueXml)
                .NotEmpty()
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueRequiredForSet))
                .When(x => x.Operation == CosemOperation.Set);

            RuleFor(x => x.ValueXml).MaximumLength(MaxValueXmlLength);

            RuleFor(x => x.ValueXml)
                .Must(xml => xml is not null && !CosemData.ParseSingle(xml).IsError)
                .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemValueXmlFormat))
                .When(x => x.Operation != CosemOperation.Get && !string.IsNullOrWhiteSpace(x.ValueXml));
        },
        catalog: () => RuleFor(x => x.ValueXml)
            .MustAsync(async (command, _, cancellationToken) => !await check.WritesSecretAsync(
                command.Id, command.Operation, command.ClassId, command.Obis, command.Index, cancellationToken))
            .WithMessage(_ => ValidationTexts.Template(DeviceProfileTexts.CosemSecretFreeForm)));
}
