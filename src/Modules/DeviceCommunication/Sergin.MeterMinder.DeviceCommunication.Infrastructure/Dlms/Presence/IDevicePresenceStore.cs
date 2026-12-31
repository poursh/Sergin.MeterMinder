using System.Diagnostics;
using Npgsql;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>Where a Connector says which devices are connected to it (<c>dc.device_presence</c>), for the pages to show.</summary>
internal interface IDevicePresenceStore
{
    /// <summary>
    /// In one transaction, marks these devices as seen now by this connector and deletes its other rows. The newest connection of
    /// a device wins: a device that another connector holds by a later connection is left to it.
    /// </summary>
    Task RenewAsync(string connector, IReadOnlyCollection<ConnectedDevice> connected, CancellationToken cancellationToken);
}

/// <summary>
/// A device with an open connection here, by its profile, and when the connection started: a <see cref="Stopwatch"/> timestamp,
/// so a change of this host's clock does not move it.
/// </summary>
internal sealed record ConnectedDevice(Guid ProfileId, long StartedAt);

/// <summary>
/// <see cref="IDevicePresenceStore"/> over <c>dc.device_presence</c>, two statements whatever the number of devices.
/// <para>
/// A meter that dials another Connector leaves its old socket open for up to two minutes, until keep-alive finds it dead, and the
/// old Connector renews it meanwhile. So a connection takes a row over only when it started later than the row's. One that lost a
/// device is remembered here and never sent again, else it would take the device back once the winner hangs up.
/// </para>
/// <para>
/// Start times are compared on the database's clock: this host sends how long ago the connection started, measured without its
/// own clock, so a host whose clock is wrong or is set while a device is connected neither wins nor loses a device by it.
/// </para>
/// </summary>
internal sealed class DevicePresenceStore(string connectionString) : IDevicePresenceStore
{
    // Sorted, so two Connectors that upsert the same devices lock those rows in the same order. The delete below locks in no such
    // order, so two renewals can still deadlock: the one Postgres cancels is tried again.
    // The start is worked out again at each renewal and differs by the time the statement took, so the stored one stands unless
    // the connection is another one.
    private const string Upsert =
        """
        INSERT INTO dc.device_presence AS held (device_profile_id, connector, connected_at_utc, last_seen_at_utc)
        SELECT p.id, @Connector, now() - make_interval(secs => c.age), now()
        FROM unnest(@ProfileIds, @Ages) AS c(id, age)
        JOIN dc.device_profile p ON p.id = c.id AND p.deleted_at_utc IS NULL
        ORDER BY p.id
        ON CONFLICT (device_profile_id) DO UPDATE
        SET connector = EXCLUDED.connector, last_seen_at_utc = EXCLUDED.last_seen_at_utc,
            connected_at_utc = CASE
                WHEN held.connector = EXCLUDED.connector AND EXCLUDED.connected_at_utc < held.connected_at_utc + interval '1 second'
                THEN held.connected_at_utc ELSE EXCLUDED.connected_at_utc END
        WHERE held.connector = EXCLUDED.connector OR held.connected_at_utc < EXCLUDED.connected_at_utc
        RETURNING device_profile_id;
        """;

    private const string DeleteOthers =
        "DELETE FROM dc.device_presence WHERE connector = @Connector AND device_profile_id <> ALL(@Written);";

    // The connections that lost their device, by profile and start.
    private readonly HashSet<ConnectedDevice> lost = [];
    private readonly Lock gate = new();

    public async Task RenewAsync(string connector, IReadOnlyCollection<ConnectedDevice> connected, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(connector);
        ArgumentNullException.ThrowIfNull(connected);

        ConnectedDevice[] sent = WithoutLost(connected);
        Guid[] written;
        try
        {
            written = await WriteAsync(connector, sent, cancellationToken);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.DeadlockDetected)
        {
            written = await WriteAsync(connector, sent, cancellationToken);
        }

        // Not written: another Connector has a later connection of the device, or its profile is retired, which is for good.
        lock (gate)
        {
            lost.UnionWith(sent.ExceptBy(written, device => device.ProfileId));
        }
    }

    /// <summary>One transaction; answers the profiles whose row is now this connector's.</summary>
    private async Task<Guid[]> WriteAsync(string connector, ConnectedDevice[] sent, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        Guid[] written = [];
        if (sent.Length > 0)
        {
            written =
            [
                .. await connection.QueryAsync<Guid>(new CommandDefinition(
                    Upsert,
                    new
                    {
                        Connector = connector,
                        ProfileIds = sent.Select(device => device.ProfileId).ToArray(),
                        Ages = sent.Select(device => Stopwatch.GetElapsedTime(device.StartedAt).TotalSeconds).ToArray(),
                    },
                    transaction,
                    cancellationToken: cancellationToken)),
            ];
        }

        await connection.ExecuteAsync(new CommandDefinition(
            DeleteOthers, new { Connector = connector, Written = written }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);

        return written;
    }

    /// <summary>One connection per profile, the latest: a renamed device may still have a socket open under its old name.</summary>
    private ConnectedDevice[] WithoutLost(IReadOnlyCollection<ConnectedDevice> connected)
    {
        lock (gate)
        {
            lost.IntersectWith(connected);

            return
            [
                .. connected.GroupBy(device => device.ProfileId)
                    .Select(devices => devices.MaxBy(device => device.StartedAt)!)
                    .Where(device => !lost.Contains(device)),
            ];
        }
    }
}
