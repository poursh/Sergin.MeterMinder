using System.Net.Sockets;
using System.Xml.Linq;
using ErrorOr;
using Microsoft.Extensions.Logging;
using Sergin.Dlms;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Apdu.Responses;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.Dlms.Protocols.Wrapper;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>What a meter made of a request.</summary>
/// <param name="Succeeded">The meter answered success.</param>
/// <param name="ResultCode">The meter's data-access or action result when it refused; null on success or when it never answered.</param>
/// <param name="ResultXml">The data element the meter returned, if any.</param>
/// <param name="Error">Why there is no answer from the meter (no association, a broken connection, an unreadable answer).</param>
public sealed record CosemSendResult(bool Succeeded, string? ResultCode, string? ResultXml, string? Error);

/// <summary>
/// Sends one COSEM request on a meter's open connection: one association with the meter's configuration, the request, release.
/// The caller holds the meter's <see cref="MeterSessions"/> lock. A meter's refusal is a result code, not an error.
/// <para>
/// A meter behind a gateway is reached through its own view of the gateway's connection. That connection stays open when a
/// request times out, so the answer may still come while the meter's next request runs. Each request there carries another
/// invoke id than the one before it, and an answer with a different one is never taken for its result. The same goes for a DCU that
/// signs in with a password: its answers have no prefix, so a late one meets whatever request waits next.
/// </para>
/// </summary>
internal sealed partial class CosemRequestSender(
    IDeviceConfigurationProvider configurations, IdentifiedDevices identified, GatewayInvokeIds invokeIds, CosemWorkSecrets secrets,
    IDeviceDirectory directory, IDateTimeProvider clock, ILogger<CosemRequestSender> logger)
    : ICosemRequestSender
{
    private const int WrapperHeaderLength = 8;

    public async Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(work);

        if (secrets.WithholdsFrames(work))
        {
            // The connection logs every frame, so this goes through another view of the same one, without a log. Not disposed: that
            // would close the socket. The caller holds the device's lock.
#pragma warning disable CA2000
            connection = new DeviceConnection(connection.DeviceId, connection.Connection);
#pragma warning restore CA2000
        }

        if (secrets.Open(work) is not { } opened)
        {
            LogNotSent(logger, work.Id, work.LogicalDeviceName, "its protected value could not be opened");
            return new CosemSendResult(false, null, null, DeviceProfileTexts.RequestNotSent.Default);
        }

        work = opened;
        TimeZoneInfo? zone = null;
        if (CarriesTime(work))
        {
            (zone, string? refusal) = await FindZoneAsync(work, behindGateway, cancellationToken);
            if (refusal is not null)
            {
                return new CosemSendResult(false, null, null, refusal);
            }
        }

        if (behindGateway is not null)
        {
            return await SendCheckedAsync(connection, work, () => ConnectorDeviceConfiguration.For(behindGateway), behindGateway, maxPduSize: null, zone, cancellationToken);
        }

        DeviceConfiguration? configuration;
        try
        {
            configuration = await configurations.GetConfig(work.LogicalDeviceName);
        }
#pragma warning disable CA1031 // a profile that cannot be read fails this request only; nothing was sent
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogConfigurationUnreadable(logger, ex, work.Id, work.LogicalDeviceName);
            return new CosemSendResult(false, null, null, DeviceProfileTexts.RequestNotSent.Default);
        }

        if (configuration is null)
        {
            return new CosemSendResult(false, null, null, DeviceProfileTexts.MeterNotReady.Default);
        }

        if (configuration.LowLevelSecuritySettings is not null)
        {
            // The provider has just looked the endpoint up again, so this is the size as it is now.
            int? maxPduSize = identified.TryGet(work.LogicalDeviceName, out DeviceEndpoint? endpoint) ? endpoint.MaxPduSize : null;

            return await SendCheckedAsync(connection, work, () => configuration, behindGateway: null, maxPduSize, zone, cancellationToken);
        }

        using var device = new DeviceContext(configuration, connection, logger);

        // The HES time is the time the request leaves, not when it was queued.
        Result<ResponseResult[]> sent = await device.SendRequestAsync(BuildRequest(work, clock.UtcNow, zone: zone), cancellationToken);

        return sent.IsSuccessfull ? Interpret(work.Operation, ResponsesOf(sent)) : new CosemSendResult(false, null, null, sent.ErrorReason.ErrorMessage);
    }

    // The times the Connector converts. One that an operator typed for a clock goes as it was typed.
    private static bool CarriesTime(CosemWork work) =>
        work.ValueXml == CosemData.HesTimeNowMarker || work.AccessSelector == CosemAccessSelection.Range;

    /// <summary>
    /// The zone of the meter's local time, null for UTC, or why nothing may be sent. A direct meter's connection profile is looked up
    /// again: its endpoint is from when it connected, and a zone corrected since must count.
    /// </summary>
    private async Task<(TimeZoneInfo? Zone, string? Refusal)> FindZoneAsync(CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
    {
        DeviceEndpoint? endpoint;
        try
        {
            endpoint = behindGateway ?? await directory.FindByProfileAsync(work.DeviceProfileId, cancellationToken);
        }
#pragma warning disable CA1031 // a profile that cannot be read fails this request only; nothing was sent
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogConfigurationUnreadable(logger, ex, work.Id, work.LogicalDeviceName);
            return (null, DeviceProfileTexts.RequestNotSent.Default);
        }

        if (endpoint is null)
        {
            return (null, DeviceProfileTexts.MeterNotReady.Default);
        }

        if (!endpoint.TryGetClockZone(out TimeZoneInfo? zone))
        {
            LogNotSent(logger, work.Id, work.LogicalDeviceName, $"this machine does not know the clock time zone '{endpoint.ClockTimeZone}'");
            return (null, DeviceProfileTexts.RequestNotSent.Default);
        }

        return (zone, null);
    }

    /// <summary>
    /// For a meter behind a gateway, and for a DCU that signs in with a password. The errors here are stored for a reader who may
    /// not see the gateway, and who must know whether the device may have acted: a request that was never sent, a timeout, a
    /// lost connection and an answer that cannot be read have texts of their own. The log gets what the library threw, but for an unreadable answer only
    /// its type.
    /// </summary>
    private async Task<CosemSendResult> SendCheckedAsync(
        DeviceConnection connection, CosemWork work, Func<DeviceConfiguration> configure, DeviceEndpoint? behindGateway, int? maxPduSize,
        TimeZoneInfo? zone, CancellationToken cancellationToken)
    {
        string invokeId = invokeIds.Next(work.DeviceProfileId);
        if (Prepare(work, configure, invokeId, zone) is not var (configuration, request, apduLength))
        {
            return new CosemSendResult(false, null, null, DeviceProfileTexts.RequestNotSent.Default);
        }

        // Such a device takes a request whole or not at all.
        if (apduLength > maxPduSize)
        {
            LogTooLarge(logger, work.Id, work.LogicalDeviceName, apduLength, maxPduSize.Value);
            return new CosemSendResult(false, null, null, DeviceProfileTexts.CosemRequestTooLarge.Default);
        }

        using DeviceConnection? view = behindGateway is null ? null : MeterReader.OpenView(behindGateway, connection);

        try
        {
            using var device = new DeviceContext(configuration, view ?? connection, logger);
            Result<ResponseResult[]> sent = await device.SendRequestAsync(request, cancellationToken);
            if (!sent.IsSuccessfull)
            {
                return new CosemSendResult(false, null, null, sent.ErrorReason.ErrorMessage);
            }

            string[] responses = ResponsesOf(sent);

            return GatewayInvokeIds.Answers(responses, invokeId)
                ? Interpret(work.Operation, responses)
                : new CosemSendResult(false, null, null, DeviceProfileTexts.AnswerToEarlierRequest.Default);
        }
        catch (IOException ex) when (ex.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut })
        {
            LogTimedOut(logger, ex, work.Id, work.LogicalDeviceName);
            return new CosemSendResult(false, null, null, DeviceProfileTexts.MeterTimedOut.Default);
        }
        catch (IOException ex)
        {
            // The library does not say how far the exchange got, so the text says the device may have acted.
            LogConnectionLost(logger, ex, work.Id, work.LogicalDeviceName);
            return new CosemSendResult(false, null, null, DeviceProfileTexts.ConnectionLost.Default);
        }
#pragma warning disable CA1031 // the library throws whatever its parser meets in an answer that is not the one it waits for
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            // Not the exception itself: a parser quotes the value it could not read.
            LogUnreadable(logger, work.Id, work.LogicalDeviceName, ex.GetType().Name);
            return new CosemSendResult(false, null, null, DeviceProfileTexts.AnswerUnreadable.Default);
        }
    }

    /// <summary>
    /// Null when the request cannot be built or encoded. The library encodes it only once the device is associated, where a failure
    /// looks like an unreadable answer, so it is encoded here once before, without ciphering and only to see that it can be.
    /// </summary>
    private (DeviceConfiguration Configuration, string Request, int ApduLength)? Prepare(CosemWork work, Func<DeviceConfiguration> configure, string invokeId, TimeZoneInfo? zone)
    {
        try
        {
            DeviceConfiguration configuration = configure();
            string request = BuildRequest(work, clock.UtcNow, invokeId, zone);
            byte[] frame = new WrapperMessageBuilder(configuration.WrapperSettings, configuration.GatewaySettings).Build(request);

            return (configuration, request, frame.Length - WrapperHeaderLength);
        }
#pragma warning disable CA1031 // whatever stops it here, nothing was sent and only this request fails
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Not the exception itself: a parser quotes the value it could not read.
            LogNotSent(logger, work.Id, work.LogicalDeviceName, ex.GetType().Name);
            return null;
        }
    }

    private static string[] ResponsesOf(Result<ResponseResult[]> sent) => sent.Data is [{ } response] ? response.Responses : [];

    /// <summary>
    /// What the meter's answer to one request means. A Get answered in several blocks is joined into one answer; several
    /// answers to a Set or Action are an error.
    /// </summary>
    internal static CosemSendResult Interpret(CosemOperation operation, string[] responses)
    {
        ArgumentNullException.ThrowIfNull(responses);

        if (responses.Length == 0)
        {
            return new CosemSendResult(false, null, null, "The meter sent no answer.");
        }

        if (responses.Length > 1 && operation != CosemOperation.Get)
        {
            return new CosemSendResult(false, null, null, $"The meter answered in {responses.Length} parts to a {operation} request.");
        }

        if (operation == CosemOperation.Get)
        {
            try
            {
                responses = [GetResponseBlocks.ToNormal(responses)];
            }
            catch (ArgumentException)
            {
                // Only a block transfer can be incomplete: a single answer that is not one is simply unreadable.
                bool block = responses.Length > 1 || responses[0].Contains("GetResponseWithDataBlock", StringComparison.Ordinal);

                return new CosemSendResult(false, null, null, block ? "The meter's block answer was incomplete." : "The meter's answer could not be read.");
            }
        }

        ErrorOr<CosemValue> read = CosemData.Read(responses[0]);
        if (read.IsError)
        {
            return new CosemSendResult(false, null, null, read.FirstError.Description);
        }

        CosemValue value = read.Value;
        string? data = value.Data?.ToString(SaveOptions.DisableFormatting);

        return new CosemSendResult(value.ResultCode is null, value.ResultCode, data, null);
    }

    /// <summary>
    /// The request XML: <c>GetRequestNormal</c>, <c>SetRequestNormal</c> or <c>ActionRequestNormal</c>, invoke id and priority
    /// <paramref name="invokeIdAndPriority"/>. A Set or Action value goes as stored, except <see cref="CosemData.HesTimeNowMarker"/>, which becomes
    /// <paramref name="utcNow"/> as a COSEM date-time (deviation 0, clock status 0x00). With a <paramref name="zone"/>, that time and
    /// the limits of a range are the meter's local time instead (<see cref="CosemDateTime.LocalAt"/>). A Get with an access selector carries
    /// its <c>AccessSelection</c>; a selector on a Set or Action throws <see cref="InvalidOperationException"/>.
    /// </summary>
    internal static string BuildRequest(CosemWork work, DateTime utcNow, string invokeIdAndPriority = GatewayInvokeIds.Direct, TimeZoneInfo? zone = null)
    {
        ArgumentNullException.ThrowIfNull(work);

        var invokeId = new Unsigned8(invokeIdAndPriority);
        var classId = (Unsigned16)work.ClassId;
        var instance = new ObisCodeOctetString(Convert.ToHexString(Obis.Parse(work.Obis).Value));
        var index = new Integer8(Convert.ToHexString([work.Index]));

        if (work.AccessSelector is not null && work.Operation != CosemOperation.Get)
        {
            throw new InvalidOperationException($"A COSEM {work.Operation} request cannot carry an access selection.");
        }

        return work.Operation switch
        {
            CosemOperation.Get => Get(new GetRequestNormal(invokeId, new CosemAttributeDescriptor(classId, instance, index)).ToXml(), work, zone),
            CosemOperation.Set => new XElement(
                "SetRequest",
                new XElement(
                    "SetRequestNormal",
                    XElement.Parse(invokeId.ToXml("InvokeIdAndPriority")),
                    XElement.Parse(new CosemAttributeDescriptor(classId, instance, index).ToXml()),
                    new XElement("Data", Value(work, utcNow, zone)))).ToString(),
            CosemOperation.Action => new XElement(
                "ActionRequest",
                new XElement(
                    "ActionRequestNormal",
                    XElement.Parse(invokeId.ToXml("InvokeIdAndPriority")),
                    XElement.Parse(new MethodDescriptor(classId, instance, index).ToXml()),
                    work.ValueXml is null ? null : new XElement("MethodInvocationParameters", Value(work, utcNow, zone)))).ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(work), work.Operation, "Unknown COSEM operation."),
        };
    }

    // The selection goes after the attribute descriptor, as the selective-access GetRequestNormal has it.
    private static string Get(string requestXml, CosemWork work, TimeZoneInfo? zone)
    {
        if (work.AccessSelector is not { } selector)
        {
            return requestXml;
        }

        var request = XElement.Parse(requestXml);
        XElement descriptor = request.Element("GetRequestNormal")?.Element("AttributeDescriptor")
            ?? throw new InvalidOperationException("The Get request has no attribute descriptor.");
        string parameters = work.AccessXml ?? throw new InvalidOperationException("A COSEM access selection needs its parameters.");
        parameters = zone is null ? parameters : CosemAccessSelection.InZone(selector, parameters, zone);
        descriptor.AddAfterSelf(XElement.Parse(CosemAccessSelection.ToXml(selector, parameters)));

        return request.ToString();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "COSEM request {RequestId} for meter {LogicalDeviceName} was not sent: it could not be prepared ({Failure}).")]
    private static partial void LogNotSent(ILogger logger, Guid requestId, string logicalDeviceName, string failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "COSEM request {RequestId} for device {LogicalDeviceName} was not sent: it is {Length} bytes, and the device takes {MaxPduSize}.")]
    private static partial void LogTooLarge(ILogger logger, Guid requestId, string logicalDeviceName, int length, int maxPduSize);

    [LoggerMessage(Level = LogLevel.Error, Message = "COSEM request {RequestId} for device {LogicalDeviceName} was not sent: how to sign in to it could not be read.")]
    private static partial void LogConfigurationUnreadable(ILogger logger, Exception exception, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device {LogicalDeviceName} did not answer COSEM request {RequestId} in time.")]
    private static partial void LogTimedOut(ILogger logger, Exception exception, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Information, Message = "The connection closed before device {LogicalDeviceName} answered COSEM request {RequestId}.")]
    private static partial void LogConnectionLost(ILogger logger, Exception exception, Guid requestId, string logicalDeviceName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "What came for COSEM request {RequestId} to device {LogicalDeviceName} could not be read ({Failure}).")]
    private static partial void LogUnreadable(ILogger logger, Guid requestId, string logicalDeviceName, string failure);

    private static XElement Value(CosemWork work, DateTime utcNow, TimeZoneInfo? zone)
    {
        CosemDateTime hesTime = zone is null ? CosemDateTime.UtcNow(utcNow) : CosemDateTime.LocalAt(utcNow, zone);
        string xml = work.ValueXml == CosemData.HesTimeNowMarker
            ? CosemData.OctetString(hesTime.ToBytes())
            : work.ValueXml ?? throw new InvalidOperationException($"A COSEM {work.Operation} request needs a value.");

        ErrorOr<XElement> element = CosemData.ParseSingle(xml);
        return element.IsError ? throw new InvalidOperationException(element.FirstError.Description) : element.Value;
    }
}
