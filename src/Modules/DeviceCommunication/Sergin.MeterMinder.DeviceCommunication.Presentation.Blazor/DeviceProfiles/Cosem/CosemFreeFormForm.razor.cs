using Microsoft.AspNetCore.Components;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>
/// The free-form tab, shown only with <c>permission.dc.devices.cosem-free-form</c>: a <see cref="SendCosemRequestCommand"/>
/// by operation, class id, OBIS code and index, with the value XML for Set and Action (an empty Action value sends none).
/// A Set or an Action always asks first. The OBIS format and the value XML are judged by the command's validator when sent.
/// </summary>
public sealed partial class CosemFreeFormForm
{
    private static readonly CosemOperation[] Operations = [CosemOperation.Get, CosemOperation.Set, CosemOperation.Action];

    private CosemOperation operation = CosemOperation.Get;
    private int classId = 8;
    private string? obis;
    private int index = 2;
    private string? valueXml;

    /// <summary>True while the page sends: Send is disabled.</summary>
    [Parameter]
    public bool Busy { get; set; }

    [Parameter]
    public EventCallback<CosemSend> OnSend { get; set; }

    [Inject]
    private IStringLocalizer Localizer { get; set; } = default!;

    private bool CanSend => !Busy
        && classId is >= 1 and <= ushort.MaxValue
        && index is >= 1 and <= byte.MaxValue
        && !string.IsNullOrWhiteSpace(obis);

    private string OperationText(CosemOperation value) => Localizer.Text(DeviceProfileTexts.OperationValues.For(value));

    private string? Hint(FieldText field) => field.Hint is { } hint ? Localizer.Text(hint) : null;

    private string? Placeholder(FieldText field) => field.Placeholder is { } placeholder ? Localizer.Text(placeholder) : null;

    private async Task SendAsync()
    {
        if (!CanSend)
        {
            return;
        }

        string code = obis!.Trim();
        string? value = operation == CosemOperation.Get || string.IsNullOrWhiteSpace(valueXml) ? null : valueXml.Trim();
        var template = new SendCosemRequestCommand(
            new DeviceProfileId(Guid.Empty), operation, (ushort)classId, code, (byte)index, value);

        string? confirm = operation == CosemOperation.Get
            ? null
            : Localizer.Text(CosemUiTexts.FreeFormConfirm, new
            {
                Request = CosemRequestText.FreeForm(Localizer, operation, classId, code, index),
            });

        await OnSend.InvokeAsync(new CosemSend(template, confirm));
    }
}
