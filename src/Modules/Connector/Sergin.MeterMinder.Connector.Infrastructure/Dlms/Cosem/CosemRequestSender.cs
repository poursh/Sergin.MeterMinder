using System.Collections.Concurrent;
using System.Globalization;
using System.Xml;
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
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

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
/// invoke id than the one before it, and an answer with a different one is never taken for its result.
/// </para>
/// </summary>
internal sealed class CosemRequestSender(IDeviceConfigurationProvider configurations, IDateTimeProvider clock, ILogger<CosemRequestSender> logger)
    : ICosemRequestSender
{
    private const string DirectInvokeId = "C1";

    // Of the 16 invoke ids, the library takes 0 (association) and 1 (frame counter, next block), and MeterReader 1.
    private const int FirstInvokeId = 2;
    private const int InvokeIds = 14;

    private readonly ConcurrentDictionary<Guid, int> sentThroughGateway = new();

    public async Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(work);

        DeviceConfiguration configuration = behindGateway is null
            ? await configurations.GetConfig(work.LogicalDeviceName)
            : ConnectorDeviceConfiguration.For(behindGateway);
        using DeviceConnection? view = behindGateway is null ? null : MeterReader.OpenView(behindGateway, connection);
        using var device = new DeviceContext(configuration, view ?? connection, logger);
        string invokeId = behindGateway is null ? DirectInvokeId : NextInvokeId(behindGateway.ProfileId);

        // The HES time is the time the request leaves, not when it was queued.
        Result<ResponseResult[]> sent = await device.SendRequestAsync(BuildRequest(work, clock.UtcNow, invokeId), cancellationToken);
        if (!sent.IsSuccessfull)
        {
            return new CosemSendResult(false, null, null, sent.ErrorReason.ErrorMessage);
        }

        string[] responses = sent.Data is [{ } response] ? response.Responses : [];

        return behindGateway is not null && !Answers(responses, invokeId)
            ? new CosemSendResult(false, null, null, DeviceProfileTexts.AnswerToEarlierRequest.Default)
            : Interpret(work.Operation, responses);
    }

    private string NextInvokeId(Guid profileId)
    {
        int count = sentThroughGateway.AddOrUpdate(profileId, 0, static (_, last) => (last + 1) % InvokeIds);

        return string.Create(CultureInfo.InvariantCulture, $"C{FirstInvokeId + count:X}");
    }

    /// <summary>
    /// False when the answer carries an invoke id (the low four bits) other than the request's. The first block of an answer in
    /// blocks tells it: the library asks for the others with an id of its own. An answer without one is left to
    /// <see cref="Interpret"/>, which reads no result in it.
    /// </summary>
    internal static bool Answers(string[] responses, string invokeId)
    {
        ArgumentNullException.ThrowIfNull(responses);
        ArgumentException.ThrowIfNullOrEmpty(invokeId);

        if (responses.Length == 0)
        {
            return true;
        }

        try
        {
            string? answered = XElement.Parse(responses[0]).Descendants("InvokeIdAndPriority").FirstOrDefault()?.Attribute("Value")?.Value;

            return answered is not { Length: > 0 } || char.ToUpperInvariant(answered[^1]) == char.ToUpperInvariant(invokeId[^1]);
        }
        catch (XmlException)
        {
            return true;
        }
    }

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
    /// <paramref name="utcNow"/> as a COSEM date-time (deviation 0, clock status 0x00). A Get with an access selector carries
    /// its <c>AccessSelection</c>; a selector on a Set or Action throws <see cref="InvalidOperationException"/>.
    /// </summary>
    internal static string BuildRequest(CosemWork work, DateTime utcNow, string invokeIdAndPriority = DirectInvokeId)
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
            CosemOperation.Get => Get(new GetRequestNormal(invokeId, new CosemAttributeDescriptor(classId, instance, index)).ToXml(), work),
            CosemOperation.Set => new XElement(
                "SetRequest",
                new XElement(
                    "SetRequestNormal",
                    XElement.Parse(invokeId.ToXml("InvokeIdAndPriority")),
                    XElement.Parse(new CosemAttributeDescriptor(classId, instance, index).ToXml()),
                    new XElement("Data", Value(work, utcNow)))).ToString(),
            CosemOperation.Action => new XElement(
                "ActionRequest",
                new XElement(
                    "ActionRequestNormal",
                    XElement.Parse(invokeId.ToXml("InvokeIdAndPriority")),
                    XElement.Parse(new MethodDescriptor(classId, instance, index).ToXml()),
                    work.ValueXml is null ? null : new XElement("MethodInvocationParameters", Value(work, utcNow)))).ToString(),
            _ => throw new ArgumentOutOfRangeException(nameof(work), work.Operation, "Unknown COSEM operation."),
        };
    }

    // The selection goes after the attribute descriptor, as the selective-access GetRequestNormal has it.
    private static string Get(string requestXml, CosemWork work)
    {
        if (work.AccessSelector is not { } selector)
        {
            return requestXml;
        }

        var request = XElement.Parse(requestXml);
        XElement descriptor = request.Element("GetRequestNormal")?.Element("AttributeDescriptor")
            ?? throw new InvalidOperationException("The Get request has no attribute descriptor.");
        string parameters = work.AccessXml ?? throw new InvalidOperationException("A COSEM access selection needs its parameters.");
        descriptor.AddAfterSelf(XElement.Parse(CosemAccessSelection.ToXml(selector, parameters)));

        return request.ToString();
    }

    private static XElement Value(CosemWork work, DateTime utcNow)
    {
        string xml = work.ValueXml == CosemData.HesTimeNowMarker
            ? CosemData.OctetString(CosemDateTime.UtcNow(utcNow).ToBytes())
            : work.ValueXml ?? throw new InvalidOperationException($"A COSEM {work.Operation} request needs a value.");

        ErrorOr<XElement> element = CosemData.ParseSingle(xml);
        return element.IsError ? throw new InvalidOperationException(element.FirstError.Description) : element.Value;
    }
}
