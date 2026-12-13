using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Sergin.Dlms;
using Sergin.Dlms.Connections;
using Sergin.Dlms.Cosem;
using Sergin.Dlms.Cosem.Apdu.Requests;
using Sergin.Dlms.Cosem.Asn;
using Sergin.Dlms.Cosem.Models;
using Sergin.Dlms.Server.Hosting.DlmsService.Interfaces;
using Sergin.SharedKernel.Application.Times;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Reads a meter once it is identified: one HLS-GMAC association, the clock, device ID 1 and active energy import,
/// then release, and records the read on the meter's profile, which publishes <c>cn.device.read.v1</c>. The connection
/// stays open either way.
/// </summary>
internal sealed partial class FirstContactReader(
    IDeviceConfigurationProvider configurations,
    IdentifiedDevices identified,
    IDeviceDirectory directory,
    OnlineDevices online,
    MeterSessions sessions,
    IDateTimeProvider clock,
    ILogger<FirstContactReader> logger) : IDeviceConnectedHandler
{
    private const string Step = "associate-and-read";
    private const string RecordStep = "record-read";

    private static readonly ApduRequest[] reads =
    [
        Get(8, "0-0:1.0.0*255"),
        Get(1, "0-0:96.1.0*255"),
        Get(3, "1-0:1.8.0*255"),
    ];

    public async Task OnConnectedAsync(DeviceConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);

        string id = connection.DeviceId;
        online.Connected(connection);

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

            var reading = new DeviceReading(
                id,
                ParseClock(DataOf(result.Data[0]).Hex),
                Encoding.ASCII.GetString(Convert.FromHexString(DataOf(result.Data[1]).Hex)),
                long.Parse(DataOf(result.Data[2]).Hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)));

            await RecordAsync(id, reading, cancellationToken);
        }
#pragma warning disable CA1031 // a meter that cannot be read is logged; its connection and every other meter carry on
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Fail(id, ex.Message);
        }
    }

    /// <summary>A read that cannot be recorded did not leave the Connector, so it counts as a failure at its own step.</summary>
    private async Task RecordAsync(string id, DeviceReading reading, CancellationToken cancellationToken)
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
            return;
        }

        online.Read(reading);
        LogRead(logger, id, reading.MeterClock, reading.SerialNumber, reading.EnergyWh);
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
    /// A DLMS date-time (12 bytes): year (2), month, day, day of week, hour, minute, second, hundredths,
    /// deviation (2, minutes, UTC minus local; 0x8000 when not specified), clock status.
    /// </summary>
    private static DateTimeOffset ParseClock(string hex)
    {
        byte[] b = Convert.FromHexString(hex);
        short deviation = BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(9));
        TimeSpan offset = deviation == short.MinValue ? TimeSpan.Zero : TimeSpan.FromMinutes(-deviation);
        int hundredths = b[8] == 0xFF ? 0 : b[8];

        return new DateTimeOffset((b[0] << 8) | b[1], b[2], b[3], b[5], b[6], b[7], hundredths * 10, offset);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter {LogicalDeviceName} read: clock {Clock:O}, serial {SerialNumber}, active energy import {EnergyWh} Wh.")]
    private static partial void LogRead(ILogger logger, string logicalDeviceName, DateTimeOffset clock, string serialNumber, long energyWh);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meter {LogicalDeviceName} could not be read at step {Step}: {Error}")]
    private static partial void LogFailed(ILogger logger, string logicalDeviceName, string step, string error);
}
