using System.Text.Json;
using System.Text.Json.Serialization;
using ErrorOr;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;

/// <summary>
/// <see cref="IObjectListStore"/> over <c>dc.cosem_object</c> and <c>dc.device_object_list_read</c>. The operator's read
/// (<see cref="CosemRequestQueue.CompleteAsync"/>) and the automatic one (<see cref="StoreAsync"/>) both write through
/// <see cref="ReplaceAsync"/>, so the same answer leaves the same rows and record. Never touches <c>dc.device_profile</c>.
/// </summary>
internal sealed class ObjectListStore(string connectionString) : IObjectListStore
{
    /// <summary>A failed automatic read is tried again after this long, under the same firmware.</summary>
    internal static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(24);

    // [{"index":1,"mode":1},{"index":2,"mode":1,"selectors":[1]}]
    private static readonly JsonSerializerOptions accessJson = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    // The firmware counts only when it was reported on this very connection: the subquery is null otherwise, and so is the stamp.
    private const string UpsertRecord =
        """
        INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware, failed_firmware, failed_at_utc)
        VALUES (
            @ProfileId, @ReadAtUtc, @Count,
            (SELECT reported_firmware FROM dc.device_profile
             WHERE id = @ProfileId AND deleted_at_utc IS NULL AND reported_firmware_at_utc >= @ConnectedAtUtc),
            NULL, NULL)
        ON CONFLICT (device_profile_id) DO UPDATE
        SET read_at_utc = EXCLUDED.read_at_utc, object_count = EXCLUDED.object_count, firmware = EXCLUDED.firmware,
            failed_firmware = NULL, failed_at_utc = NULL;
        """;

    public async Task<string?> FindDueAsync(Guid profileId, DateTime connectedAtUtc, DateTime utcNow, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);

        // Reported before this connection, or not at all: it may be an older firmware than the one the meter runs now.
        return await connection.QuerySingleOrDefaultAsync<string?>(
            new CommandDefinition(
                """
                SELECT p.reported_firmware
                FROM dc.device_profile p
                LEFT JOIN dc.device_object_list_read rr ON rr.device_profile_id = p.id
                WHERE p.id = @ProfileId AND p.deleted_at_utc IS NULL
                  AND p.reported_firmware IS NOT NULL AND p.reported_firmware_at_utc >= @ConnectedAtUtc
                  AND NOT COALESCE(rr.read_at_utc IS NOT NULL AND rr.firmware = p.reported_firmware, false)
                  AND NOT COALESCE(rr.failed_firmware = p.reported_firmware AND rr.failed_at_utc > @RetryFromUtc, false);
                """,
                new { ProfileId = profileId, ConnectedAtUtc = connectedAtUtc, RetryFromUtc = utcNow - RetryAfterFailure },
                cancellationToken: cancellationToken));
    }

    public async Task<bool> StoreAsync(Guid profileId, string resultXml, DateTime connectedAtUtc, DateTime readAtUtc, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

        ErrorOr<Success> replaced = await ReplaceAsync(connection, transaction, profileId, resultXml, connectedAtUtc, readAtUtc, cancellationToken);
        if (replaced.IsError)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task RecordFailureAsync(Guid profileId, string firmware, DateTime failedAtUtc, CancellationToken cancellationToken)
    {
        await using NpgsqlConnection connection = await OpenAsync(cancellationToken);
        await connection.ExecuteAsync(
            new CommandDefinition(
                """
                INSERT INTO dc.device_object_list_read (device_profile_id, failed_firmware, failed_at_utc)
                VALUES (@ProfileId, @Firmware, @FailedAtUtc)
                ON CONFLICT (device_profile_id) DO UPDATE SET failed_firmware = EXCLUDED.failed_firmware, failed_at_utc = EXCLUDED.failed_at_utc;
                """,
                new { ProfileId = profileId, Firmware = firmware, FailedAtUtc = failedAtUtc },
                cancellationToken: cancellationToken));
    }

    /// <summary>
    /// Replaces the profile's rows and read record inside <paramref name="transaction"/>. An answer that cannot be read is an
    /// error and nothing is written. A list of no objects is a read like any other.
    /// </summary>
    internal static async Task<ErrorOr<Success>> ReplaceAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid profileId,
        string resultXml,
        DateTime connectedAtUtc,
        DateTime readAtUtc,
        CancellationToken cancellationToken)
    {
        ErrorOr<IReadOnlyList<CosemDiscoveredObject>> parsed = CosemObjectListParser.Parse(resultXml);
        if (parsed.IsError)
        {
            return parsed.Errors;
        }

        // First one wins: the key is (profile, obis, class), and a repeat would abort the whole write.
        CosemDiscoveredObject[] objects = [.. parsed.Value.DistinctBy(o => (o.Obis, o.ClassId))];

        await connection.ExecuteAsync(
            new CommandDefinition(
                "DELETE FROM dc.cosem_object WHERE device_profile_id = @ProfileId;",
                new { ProfileId = profileId },
                transaction,
                cancellationToken: cancellationToken));

        if (objects.Length > 0)
        {
            await connection.ExecuteAsync(
                new CommandDefinition(
                    """
                    INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                    SELECT @ProfileId, c, v, o, a::jsonb, m::jsonb, @ReadAtUtc
                    FROM unnest(@ClassIds, @Versions, @Obises, @Attributes, @Methods) AS t(c, v, o, a, m);
                    """,
                    new
                    {
                        ProfileId = profileId,
                        ReadAtUtc = readAtUtc,
                        ClassIds = objects.Select(o => (int)o.ClassId).ToArray(),
                        Versions = objects.Select(o => (short)o.Version).ToArray(),
                        Obises = objects.Select(o => o.Obis).ToArray(),
                        Attributes = objects.Select(o => AccessJson(o.Attributes)).ToArray(),
                        Methods = objects.Select(o => AccessJson(o.Methods)).ToArray(),
                    },
                    transaction,
                    cancellationToken: cancellationToken));
        }

        await connection.ExecuteAsync(
            new CommandDefinition(
                UpsertRecord,
                new { ProfileId = profileId, ReadAtUtc = readAtUtc, Count = objects.Length, ConnectedAtUtc = connectedAtUtc },
                transaction,
                cancellationToken: cancellationToken));

        return Result.Success;
    }

    private static string AccessJson(IReadOnlyList<CosemAccessItem> items) => JsonSerializer.Serialize(items, accessJson);

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
