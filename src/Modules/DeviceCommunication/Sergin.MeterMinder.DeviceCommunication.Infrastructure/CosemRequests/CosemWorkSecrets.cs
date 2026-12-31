using ErrorOr;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// The secrets of a claimed request: its value is opened just before it is sent, and what its device's standard names secret in
/// the answer is hidden before anything stores or logs it.
/// </summary>
internal sealed class CosemWorkSecrets(DeviceStandardRegistry standards, ICosemValueProtector protector)
{
    /// <summary>The request with its value in clear; null when the value cannot be opened, and then nothing may be sent.</summary>
    public CosemWork? Open(CosemWork work)
    {
        ArgumentNullException.ThrowIfNull(work);

        if (!work.ValueIsProtected)
        {
            return work;
        }

        return work.ValueXml is { } value && protector.Unprotect(value) is { } xml ? work with { ValueXml = xml, ValueIsProtected = false } : null;
    }

    /// <summary>What may be stored of <paramref name="result"/>: an answer that should hold a secret but has another form is not.</summary>
    public CosemSendResult Hide(CosemWork work, CosemSendResult result)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(result);

        if (result.ResultXml is not { } xml || work.Operation != CosemOperation.Get || SecretShapeOf(work) is not { } shape)
        {
            return result;
        }

        ErrorOr<string> hidden = CosemShapeSecrets.Hide(shape, xml);

        return hidden.IsError
            ? new CosemSendResult(false, null, null, DeviceProfileTexts.CosemSecretUnreadable.Default)
            : result with { ResultXml = hidden.Value };
    }

    /// <summary>
    /// True when the frames of the request must not be logged: the device's standard has secrets. For all its requests, not only
    /// those with a secret, since an answer that comes late meets the request after its own.
    /// </summary>
    public bool WithholdsFrames(CosemWork work)
    {
        ArgumentNullException.ThrowIfNull(work);

        return work.ValueIsProtected
            || StandardOf(work) is { } standard
                && standard.Objects.Objects.SelectMany(item => item.Attributes ?? []).Any(attribute => attribute.Shape is { } shape && CosemShapeSecrets.Has(shape));
    }

    private CosemShape? SecretShapeOf(CosemWork work) =>
        StandardOf(work) is { } standard && Obis.Parse(work.Obis) is { IsError: false, Value: var code }
            ? CosemShapeSecrets.OfAttribute(standard.Objects, work.ClassId, Obis.Format(code), work.Index)
            : null;

    private IDeviceStandard? StandardOf(CosemWork work) =>
        work.Standard is { } code && standards.TryGet(new DeviceStandardCode(code), out IDeviceStandard? standard) ? standard : null;
}
