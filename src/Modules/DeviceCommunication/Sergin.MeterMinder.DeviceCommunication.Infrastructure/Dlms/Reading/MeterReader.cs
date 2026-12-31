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
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The reading steps of a device, whoever asks for them: one association for the clock, device ID 1 and active energy
/// import, then release, and records the read on the device's profile, which publishes <c>dc.device.read.v1</c>. Then a second
/// association reads the firmware (its own step, <c>read-firmware</c>), so a meter that refuses or lacks that object still has
/// its clock, serial and energy recorded, and a third one the object list when one is due, except for a DCU that signs in with a
/// password: its vendor's document lists no such object. A step that fails is logged and
/// recorded in <see cref="OnlineDevices"/>, and ends the read. The connection stays open either way.
/// <para>
/// Each request to a meter behind a gateway carries an invoke id of its own (<see cref="GatewayInvokeIds"/>). An answer with
/// another one belongs to an earlier request: it fails the step and is never recorded.
/// </para>
/// </summary>
internal sealed partial class MeterReader(
    IDeviceDirectory directory,
    OnlineDevices online,
    IObjectListStore objectLists,
    MeterSessions sessions,
    GatewayInvokeIds invokeIds,
    IDateTimeProvider clock,
    ILogger<MeterReader> logger)
{
    internal const string Step = "associate-and-read";
    private const string RecordStep = "record-read";
    private const string FirmwareStep = "read-firmware";
    private const string DiscoverStep = "discover-objects";

    // A gateway measures no energy: asking for it would fail the whole read.
    private static readonly (ushort ClassId, string Obis)[] gatewayReads = [(8, "0-0:1.0.0*255"), (1, "0-0:96.1.0*255")];

    private static readonly (ushort ClassId, string Obis)[] meterReads = [.. gatewayReads, (3, "1-0:1.8.0*255")];

    /// <summary>Runs the steps. The caller must not hold the device's <see cref="MeterSessions"/> lock: this takes it for the whole read.</summary>
    /// <param name="connection">
    /// The device's own connection, or for a meter with a <see cref="DeviceEndpoint.Route"/> its gateway's: this opens the
    /// meter's view of it, so never pass a view.
    /// </param>
    /// <param name="connectedAtUtc">When <paramref name="connection"/> started.</param>
    /// <returns>
    /// Whether the first step was read and recorded: the clock and serial number, and a meter's energy. True also when a later step
    /// failed.
    /// </returns>
    public Task<bool> ReadAsync(DeviceEndpoint endpoint, DeviceConnection connection, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        return ReadAsync(endpoint.LogicalDeviceName, _ => Task.FromResult<DeviceEndpoint?>(endpoint), connection, connectedAtUtc, cancellationToken);
    }

    /// <summary>
    /// As the other overload, for a device whose settings may change while this waits for its lock: they are asked for once the
    /// lock is held.
    /// </summary>
    /// <param name="logicalDeviceName">The device whose lock is taken. The endpoint must be of the same name.</param>
    /// <param name="resolve">The endpoint as it is now; null when the device is not to be read. What it throws reaches the caller.</param>
    public async Task<bool> ReadAsync(
        string logicalDeviceName,
        Func<CancellationToken, Task<DeviceEndpoint?>> resolve,
        DeviceConnection connection,
        DateTime connectedAtUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        ArgumentNullException.ThrowIfNull(connection);

        // The meter's lock covers the whole association, shared with operator requests on this socket.
        await using IAsyncDisposable session = await sessions.EnterAsync(logicalDeviceName, cancellationToken);

        return await resolve(cancellationToken) is { } endpoint && await ReadHeldAsync(endpoint, connection, connectedAtUtc, cancellationToken);
    }

    /// <summary>The steps, with the device's lock held.</summary>
    private async Task<bool> ReadHeldAsync(
        DeviceEndpoint endpoint, DeviceConnection connection, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        string id = endpoint.LogicalDeviceName;
        bool recorded = false;

        try
        {
            using DeviceConnection? view = OpenView(endpoint, connection);
            using var device = new DeviceContext(ConnectorDeviceConfiguration.For(endpoint), view ?? connection, logger);
            ResponseResult[] answers = await GetAsync(endpoint, device, endpoint.IsGateway ? gatewayReads : meterReads, cancellationToken);

            // A zone this machine does not know leaves the deviation unknown, which is logged below.
            _ = endpoint.TryGetClockZone(out TimeZoneInfo? zone);
            (DateTimeOffset meterClock, bool deviationKnown) = ParseClock(DataOf(answers[0]).Hex, zone);
            if (!deviationKnown)
            {
                LogDeviationNotSpecified(logger, id, meterClock.DateTime);
            }

            var reading = new DeviceReading(
                id,
                meterClock,
                ParseSerial(DataOf(answers[1]).Hex),
                endpoint.IsGateway ? null : ParseEnergy(endpoint, answers[2]),
                new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)));

            recorded = await RecordAsync(endpoint, reading, cancellationToken);
            bool hasObjectList = endpoint is { Password: null } or { Route: not null };
            if (recorded && await ReadFirmwareAsync(endpoint, device, cancellationToken) && hasObjectList)
            {
                await DiscoverObjectsAsync(endpoint, device, connectedAtUtc, cancellationToken);
            }
        }
#pragma warning disable CA1031 // a meter that cannot be read is logged; its connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Fail(id, Step, ex.Message);
        }

        return recorded;
    }

    /// <summary>Reads attribute 2 of these objects in one association, in this order.</summary>
    /// <exception cref="InvalidOperationException">The meter refused the association or a request.</exception>
    /// <exception cref="InvalidDataException">Behind a gateway, an answer belongs to an earlier request.</exception>
    private async Task<ResponseResult[]> GetAsync(
        DeviceEndpoint endpoint, DeviceContext device, (ushort ClassId, string Obis)[] objects, CancellationToken cancellationToken)
    {
        bool behindGateway = endpoint.Route is not null;
        string[] ids = [.. objects.Select(_ => behindGateway ? invokeIds.Next(endpoint.ProfileId) : GatewayInvokeIds.Direct)];
        ApduRequest[] requests =
        [
            .. objects.Zip(ids, (target, id) => new GetRequestNormal(
                new Unsigned8(id),
                new CosemAttributeDescriptor((Unsigned16)target.ClassId, ObisCodeOctetString.CreateFromObjectId(target.Obis), (Integer8)2))),
        ];

        Result<ResponseResult[]> result = await device.SendRequestAsync(requests, cancellationToken);
        if (!result.IsSuccessfull)
        {
            throw new InvalidOperationException(result.ErrorReason.ErrorMessage);
        }

        return !behindGateway || result.Data.Zip(ids).All(answer => GatewayInvokeIds.Answers(answer.First.Responses, answer.Second))
            ? result.Data
            : throw new InvalidDataException("The answer belongs to an earlier request.");
    }

    /// <summary>
    /// The meter's view of its gateway's connection, with the meter's own response timeout; null for a device that connects itself.
    /// </summary>
    /// <exception cref="IOException">The gateway's connection is closed. The message never names the gateway: it is stored on a request, whose reader may not see that gateway.</exception>
    internal static DeviceConnection? OpenView(DeviceEndpoint endpoint, DeviceConnection connection)
    {
        if (endpoint.Route is not { } route)
        {
            return null;
        }

        const string closed = "The connection of the meter's gateway is closed.";
        if (!connection.IsConnected)
        {
            throw new IOException(closed);
        }

        try
        {
            return connection.OpenGatewayView(endpoint.LogicalDeviceName, new GatewayAddress(route.NetworkId, route.PhysicalAddress), endpoint.ResponseTimeout);
        }
        catch (InvalidOperationException ex)
        {
            // Closed since the check: the connection has no socket left, and says so with the gateway's name.
            throw new IOException(closed, ex);
        }
    }

    /// <summary>A read that cannot be recorded did not leave the Connector, so it counts as a failure at its own step; false then.</summary>
    private async Task<bool> RecordAsync(DeviceEndpoint endpoint, DeviceReading reading, CancellationToken cancellationToken)
    {
        try
        {
            await directory.RecordReadAsync(endpoint.ProfileId, reading, cancellationToken);
        }
#pragma warning disable CA1031 // a read that cannot be recorded is logged; the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Fail(endpoint.LogicalDeviceName, RecordStep, ex.Message);
            return false;
        }

        online.Read(reading);
        if (reading.EnergyWh is { } energyWh)
        {
            LogRead(logger, reading.LogicalDeviceName, reading.MeterClock, reading.SerialNumber, energyWh);
        }
        else
        {
            LogReadWithoutEnergy(logger, reading.LogicalDeviceName, reading.MeterClock, reading.SerialNumber);
        }

        return true;
    }

    /// <summary>
    /// The firmware, in an association of its own after the first reads: an octet or visible string, decoded as ASCII and
    /// recorded as read (the profile normalizes it). A meter that refuses the object or does not have it, or a text that cannot
    /// be recorded, is a failure at <see cref="FirmwareStep"/> and changes nothing stored; the first read stands.
    /// </summary>
    /// <returns>True when a firmware text was recorded.</returns>
    private async Task<bool> ReadFirmwareAsync(DeviceEndpoint endpoint, DeviceContext device, CancellationToken cancellationToken)
    {
        try
        {
            ResponseResult[] answers = await GetAsync(endpoint, device, [(1, endpoint.FirmwareObis)], cancellationToken);
            (string type, string hex) = DataOf(answers[0]);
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
            Fail(endpoint.LogicalDeviceName, FirmwareStep, ex.Message);

            return false;
        }
    }

    /// <summary>
    /// The object list (class 15, <c>0-0:40.0.0*255</c>, attribute 2), in an association of its own, when the store says one is due
    /// for the firmware just recorded. A block answer is joined whole. No association, a refusal, an unreadable answer or a list
    /// the store refuses is a failure at <see cref="DiscoverStep"/>, recorded beside the last good read so it is not retried at
    /// every connection; the first read and the firmware stand and the meter stays usable. Cancellation records nothing.
    /// </summary>
    private async Task DiscoverObjectsAsync(DeviceEndpoint endpoint, DeviceContext device, DateTime connectedAtUtc, CancellationToken cancellationToken)
    {
        Guid profileId = endpoint.ProfileId;
        string? firmware = null;
        try
        {
            firmware = await objectLists.FindDueAsync(profileId, connectedAtUtc, DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc), cancellationToken);
            if (firmware is null)
            {
                return;
            }

            ResponseResult[] answers = await GetAsync(endpoint, device, [(15, "0-0:40.0.0*255")], cancellationToken);
            CosemSendResult answer = CosemRequestSender.Interpret(CosemOperation.Get, answers is [{ } response] ? response.Responses : []);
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
            Fail(endpoint.LogicalDeviceName, DiscoverStep, ex.Message);
            await RecordDiscoverFailureAsync(endpoint, firmware, cancellationToken);
        }
    }

    /// <summary>Records the failure so the same firmware is not read again at every connection. Its own error is only logged.</summary>
    private async Task RecordDiscoverFailureAsync(DeviceEndpoint endpoint, string? firmware, CancellationToken cancellationToken)
    {
        // Without a due firmware (no association, or the store failed to answer) there is nothing to record against.
        if (firmware is null)
        {
            return;
        }

        try
        {
            await objectLists.RecordFailureAsync(endpoint.ProfileId, firmware, DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc), cancellationToken);
        }
#pragma warning disable CA1031 // a failure that cannot be recorded is logged; the connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(logger, endpoint.LogicalDeviceName, DiscoverStep, ex.Message);
        }
    }

    private void Fail(string id, string step, string error)
    {
        online.Failed(id, step, error);
        LogFailed(logger, id, step, error);
    }

    /// <summary>The first data element of a Get response: its type name and its hex value.</summary>
    private static (string Type, string Hex) DataOf(ResponseResult response)
    {
        var answer = XElement.Parse(response.Responses[0]);

        // A refusal has no data element at all.
        if (answer.Descendants("Data").FirstOrDefault()?.Elements().FirstOrDefault() is not { } data)
        {
            string? result = answer.Descendants("DataAccessError").FirstOrDefault()?.Attribute("Value")?.Value;
            throw new InvalidDataException($"The meter refused the object ({result ?? "no data"}).");
        }

        if (data.Name.LocalName == "DataAccessError" || data.Attribute("Value") is null)
        {
            throw new InvalidDataException($"The meter answered {data.Name.LocalName}.");
        }

        return (data.Name.LocalName, data.Attribute("Value")!.Value);
    }

    /// <summary>
    /// The active energy import. A device with a connection of its own that answered its clock and serial number but has no such
    /// object may be a gateway whose model's copy is missing or says meter, so the error says where to look.
    /// </summary>
    private static long ParseEnergy(DeviceEndpoint endpoint, ResponseResult answer)
    {
        try
        {
            return long.Parse(DataOf(answer).Hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        catch (InvalidDataException ex) when (endpoint.Route is null)
        {
            throw new InvalidDataException(
                $"{ex.Message} It gave its clock and serial number but no active energy. If it is a gateway, check that its model is "
                + "copied to the Connector and is of the gateway kind.", ex);
        }
    }

    /// <summary>
    /// The serial number without the white space and the NULs a meter pads its texts with, as for its firmware. A NUL could not be
    /// stored in the outbox either.
    /// </summary>
    internal static string ParseSerial(string hex) => DeviceProfile.TrimFirmware(Encoding.ASCII.GetString(Convert.FromHexString(hex)));

    /// <summary>
    /// The meter's clock, read as <see cref="CosemDateTime"/> reads it (Blue Book: UTC = local + deviation). A deviation of
    /// <c>0x8000</c> is "not specified": the local time is then in <paramref name="zone"/>, that of the connection profile. Without
    /// one it has no known offset, so it is not UTC. The read event still needs an
    /// instant, so the clock is then the meter's wall time at offset zero, and <c>DeviationKnown</c> is false for the caller
    /// to say so. A date-time <see cref="CosemDateTime"/> refuses (an unspecified date, say) fails the read.
    /// </summary>
    internal static (DateTimeOffset Clock, bool DeviationKnown) ParseClock(string hex, TimeZoneInfo? zone = null)
    {
        ErrorOr<CosemDateTime> parsed = CosemDateTime.FromBytes(Convert.FromHexString(hex));
        if (parsed.IsError)
        {
            throw new InvalidDataException(parsed.FirstError.Description);
        }

        CosemDateTime clock = parsed.Value;

        return clock.DeviationMinutes is { } deviation
            ? (new DateTimeOffset(clock.DateTime, TimeSpan.FromMinutes(-deviation)), true)
            : (new DateTimeOffset(clock.DateTime, zone?.GetUtcOffset(clock.DateTime) ?? TimeSpan.Zero), zone is not null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} read: clock {Clock:O}, serial {SerialNumber}, active energy import {EnergyWh} Wh.")]
    private static partial void LogRead(ILogger logger, string logicalDeviceName, DateTimeOffset clock, string serialNumber, long energyWh);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway {LogicalDeviceName} read: clock {Clock:O}, serial {SerialNumber}.")]
    private static partial void LogReadWithoutEnergy(ILogger logger, string logicalDeviceName, DateTimeOffset clock, string serialNumber);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} reports its clock {LocalTime:s} with no deviation (0x8000, not specified); it is recorded as that wall time at UTC, which may be off by the meter's offset.")]
    private static partial void LogDeviationNotSpecified(ILogger logger, string logicalDeviceName, DateTime localTime);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} could not be read at step {Step}: {Error}")]
    private static partial void LogFailed(ILogger logger, string logicalDeviceName, string step, string error);
}
