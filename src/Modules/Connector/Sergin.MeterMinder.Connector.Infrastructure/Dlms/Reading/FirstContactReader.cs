using System.Globalization;
using System.Text;
using System.Xml.Linq;
using ErrorOr;
using Microsoft.Extensions.Logging;
using Sergin.Dlms;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.MeterMinder.Connector.Application.Contracts.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Reads a meter once it is identified: one HLS-GMAC association, the clock, device ID 1 and active energy import,
/// then release, and records the read on the meter's profile, which publishes <c>cn.device.read.v1</c>. Then a second
/// association reads the firmware (its own step, <c>read-firmware</c>), so a meter that refuses or lacks that object still
/// has its clock, serial and energy recorded. The connection stays open either way.
/// </summary>
internal sealed partial class FirstContactReader(
    IDeviceConfigurationProvider configurations,
    IdentifiedDevices identified,
    IDeviceDirectory directory,
    OnlineDevices online,
    IObjectListStore objectLists,
    MeterSessions sessions,
    IDateTimeProvider clock,
    ILogger<FirstContactReader> logger) : IDeviceConnectedHandler
{
    private const string Step = "associate-and-read";
    private const string RecordStep = "record-read";
    private const string FirmwareStep = "read-firmware";
    private const string DiscoverStep = "discover-objects";

    private static readonly ApduRequest[] reads =
    [
        Get(8, "0-0:1.0.0*255"),
        Get(1, "0-0:96.1.0*255"),
        Get(3, "1-0:1.8.0*255"),
    ];

    public async Task OnConnectedAsync(DeviceConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var connectedAtUtc = DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc);
        string id = connection.DeviceId;
        online.Connected(connection, connectedAtUtc);

        try
        {
            // The meter's lock covers the whole association, shared with operator requests on this socket.
            await using IAsyncDisposable session = await sessions.EnterAsync(id, cancellationToken);

            // On the connection this handler was given, never one looked up by name: a meter that redials during
            // its first read would otherwise get two associations on one socket.
            DeviceConfiguration configuration = await configurations.GetConfig(id);
            using var device = new DeviceContext(configuration, connection, logger);
            Result<ResponseResult[]> result = await device.SendRequestAsync(reads, cancellationToken);
            if (!result.IsSuccessfull)
            {
                Fail(id, result.ErrorReason.ErrorMessage);
                return;
            }

            (DateTimeOffset meterClock, bool deviationKnown) = ParseClock(DataOf(result.Data[0]).Hex);
            if (!deviationKnown)
            {
                LogDeviationNotSpecified(logger, id, meterClock.DateTime);
            }

            var reading = new DeviceReading(
                id,
                meterClock,
                Encoding.ASCII.GetString(Convert.FromHexString(DataOf(result.Data[1]).Hex)),
                long.Parse(DataOf(result.Data[2]).Hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)));

            if (await RecordAsync(id, reading, cancellationToken) && await ReadFirmwareAsync(id, device, cancellationToken))
            {
                await DiscoverObjectsAsync(id, device, connectedAtUtc, cancellationToken);
            }
        }
#pragma warning disable CA1031 // a meter that cannot be read is logged; its connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Fail(id, ex.Message);
        }
    }

    /// <summary>A read that cannot be recorded did not leave the Connector, so it counts as a failure at its own step; false then.</summary>
    private async Task<bool> RecordAsync(string id, DeviceReading reading, CancellationToken cancellationToken)
    {
        try
        {
            if (!identified.TryGet(id, out DeviceEndpoint? endpoint))
            {
                throw new InvalidOperationException($"No connection is identified as meter '{id}'.");
            }

            await directory.RecordReadAsync(endpoint.ProfileId, reading, cancellationToken);
        }
#pragma warning disable CA1031 // a read that cannot be recorded is logged; the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            online.Failed(id, RecordStep, ex.Message);
            LogFailed(logger, id, RecordStep, ex.Message);
            return false;
        }

        online.Read(reading);
        LogRead(logger, id, reading.MeterClock, reading.SerialNumber, reading.EnergyWh);

        return true;
    }

    /// <summary>
    /// The firmware, in an association of its own after the first reads: an octet or visible string, decoded as ASCII and
    /// recorded as read (the profile normalizes it). A meter that refuses the object or does not have it, or a text that cannot
    /// be recorded, is a failure at <see cref="FirmwareStep"/> and changes nothing stored; the first read stands.
    /// </summary>
    /// <returns>True when a firmware text was recorded.</returns>
    private async Task<bool> ReadFirmwareAsync(string id, DeviceContext device, CancellationToken cancellationToken)
    {
        try
        {
            if (!identified.TryGet(id, out DeviceEndpoint? endpoint))
            {
                throw new InvalidOperationException($"No connection is identified as meter '{id}'.");
            }

            Result<ResponseResult[]> result = await device.SendRequestAsync(Get(1, endpoint.FirmwareObis), cancellationToken);
            if (!result.IsSuccessfull)
            {
                throw new InvalidOperationException(result.ErrorReason.ErrorMessage);
            }

            (string type, string hex) = DataOf(result.Data[0]);
            ErrorOr<string> text = CosemData.AsciiText(type, hex);
            if (text.IsError)
            {
                throw new InvalidDataException(text.FirstError.Description);
            }

            string firmware = text.Value;
            await directory.RecordFirmwareAsync(
                endpoint.ProfileId, firmware, new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)), cancellationToken);

            return true;
        }
#pragma warning disable CA1031 // a firmware that cannot be read is logged; the first read, the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            online.Failed(id, FirmwareStep, ex.Message);
            LogFailed(logger, id, FirmwareStep, ex.Message);

            return false;
        }
    }

    /// <summary>
    /// The object list (class 15, <c>0-0:40.0.0*255</c>, attribute 2), in an association of its own, when the store says one is due
    /// for the firmware just recorded. A block answer is joined whole. No association, a refusal, an unreadable answer or a list
    /// the store refuses is a failure at <see cref="DiscoverStep"/>, recorded beside the last good read so it is not retried at
    /// every connection; the first read and the firmware stand and the meter stays usable. Cancellation records nothing.
    /// </summary>
    private async Task DiscoverObjectsAsync(string id, DeviceContext device, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        Guid profileId = Guid.Empty;
        string? firmware = null;
        try
        {
            if (!identified.TryGet(id, out DeviceEndpoint? endpoint))
            {
                throw new InvalidOperationException($"No connection is identified as meter '{id}'.");
            }

            profileId = endpoint.ProfileId;
            firmware = await objectLists.FindDueAsync(profileId, connectedAtUtc, DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc), cancellationToken);
            if (firmware is null)
            {
                return;
            }

            Result<ResponseResult[]> result = await device.SendRequestAsync(Get(15, "0-0:40.0.0*255"), cancellationToken);
            if (!result.IsSuccessfull)
            {
                throw new InvalidOperationException(result.ErrorReason.ErrorMessage);
            }

            CosemSendResult answer = CosemRequestSender.Interpret(CosemOperation.Get, result.Data is [{ } response] ? response.Responses : []);
            if (!answer.Succeeded)
            {
                throw new InvalidOperationException(answer.Error ?? $"The meter refused the object list ({answer.ResultCode}).");
            }

            var now = DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc);
            if (!await objectLists.StoreAsync(profileId, answer.ResultXml!, connectedAtUtc, now, cancellationToken))
            {
                throw new InvalidDataException("The meter's object list is not in the expected shape.");
            }
        }
#pragma warning disable CA1031 // an object list that cannot be read is logged; the first read, the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            online.Failed(id, DiscoverStep, ex.Message);
            LogFailed(logger, id, DiscoverStep, ex.Message);
            await RecordDiscoverFailureAsync(id, profileId, firmware, cancellationToken);
        }
    }

    /// <summary>Records the failure so the same firmware is not read again at every connection. Its own error is only logged.</summary>
    private async Task RecordDiscoverFailureAsync(string id, Guid profileId, string? firmware, CancellationToken cancellationToken)
    {
        // Without a due firmware (no association, or the store failed to answer) there is nothing to record against.
        if (firmware is null)
        {
            return;
        }

        try
        {
            await objectLists.RecordFailureAsync(profileId, firmware, DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc), cancellationToken);
        }
#pragma warning disable CA1031 // a failure that cannot be recorded is logged; the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(logger, id, DiscoverStep, ex.Message);
        }
    }

    private void Fail(string id, string error)
    {
        online.Failed(id, Step, error);
        LogFailed(logger, id, Step, error);
    }

    private static GetRequestNormal Get(ushort classId, string obis)
        => new(new Unsigned8("C1"), new CosemAttributeDescriptor((Unsigned16)classId, ObisCodeOctetString.CreateFromObjectId(obis), (Integer8)2));

    /// <summary>The first data element of a Get response: its type name and its hex value.</summary>
    private static (string Type, string Hex) DataOf(ResponseResult response)
    {
        XElement data = XElement.Parse(response.Responses[0]).Descendants("Data").First().Elements().First();
        if (data.Name.LocalName == "DataAccessError" || data.Attribute("Value") is null)
        {
            throw new InvalidDataException($"The meter answered {data.Name.LocalName}.");
        }

        return (data.Name.LocalName, data.Attribute("Value")!.Value);
    }

    /// <summary>
    /// The meter's clock, read as <see cref="CosemDateTime"/> reads it (Blue Book: UTC = local + deviation). A deviation of
    /// <c>0x8000</c> is "not specified": the local time has no known offset, so it is not UTC. The read event still needs an
    /// instant, so the clock is then the meter's wall time at offset zero, and <c>DeviationKnown</c> is false for the caller
    /// to say so. A date-time <see cref="CosemDateTime"/> refuses (an unspecified date, say) fails the read.
    /// </summary>
    internal static (DateTimeOffset Clock, bool DeviationKnown) ParseClock(string hex)
    {
        ErrorOr<CosemDateTime> parsed = CosemDateTime.FromBytes(Convert.FromHexString(hex));
        if (parsed.IsError)
        {
            throw new InvalidDataException(parsed.FirstError.Description);
        }

        CosemDateTime clock = parsed.Value;

        return clock.DeviationMinutes is { } deviation
            ? (new DateTimeOffset(clock.DateTime, TimeSpan.FromMinutes(-deviation)), true)
            : (new DateTimeOffset(clock.DateTime, TimeSpan.Zero), false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} read: clock {Clock:O}, serial {SerialNumber}, active energy import {EnergyWh} Wh.")]
    private static partial void LogRead(ILogger logger, string logicalDeviceName, DateTimeOffset clock, string serialNumber, long energyWh);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} reports its clock {LocalTime:s} with no deviation (0x8000, not specified); it is recorded as that wall time at UTC, which may be off by the meter's offset.")]
    private static partial void LogDeviationNotSpecified(ILogger logger, string logicalDeviceName, DateTime localTime);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} could not be read at step {Step}: {Error}")]
    private static partial void LogFailed(ILogger logger, string logicalDeviceName, string step, string error);
}
