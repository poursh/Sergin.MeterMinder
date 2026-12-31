using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using System.Data.Common;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles.Repositories.Queries;

// The single reads also carry the manufacturer's id (the list item has no such field). The key and password columns are never selected: each read says only whether a default is set (encryption_key IS NOT NULL). Every
// read filters deleted_at_utc IS NULL on dc.device_model_profile (raw SQL is not reached by EF's soft-delete filter); the
// model and manufacturer come from the copy of DeviceManagement's names, and the connection profile is read whether or not
// it is deleted, all by LEFT JOINs: a model profile whose model the copy lacks, or that names no connection profile, is still
// read, with no name. The standard is the stored code, which DeviceStandardCodeHandler reads; the list filter compares it.
internal sealed class DeviceModelProfileQueryRepository(IDbConnectionFactory connectionFactory, DeviceStandardRegistry standards) : IDeviceModelProfileAllQueryRepository
{
    private const string Joins =
        """
        LEFT JOIN dc.device_model m ON m.device_model_id = p.device_model_id
        LEFT JOIN dc.manufacturer f ON f.manufacturer_id = m.manufacturer_id
        LEFT JOIN dc.connection_profile c ON c.id = p.connection_profile_id
        """;

    private const string Columns =
        """
        p.id, p.device_model_id AS deviceModelId, m.name AS modelName, f.name AS manufacturerName, p.standard,
        p.connection_profile_id AS connectionProfileId, c.name AS connectionProfileName,
        p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
        p.master_key IS NOT NULL AS masterKeySet
        """;

    // The single reads' columns, in DeviceModelProfileQueryResponse's constructor order; the list shows no password.
    private const string DetailColumns = $"{Columns}, p.password IS NOT NULL AS passwordSet";

    private static readonly ListQueryColumns ListColumns = new(
        DeviceModelProfileListFields.Set,
        new Dictionary<string, string>
        {
            [DeviceModelProfileListFields.ModelName] = "m.name",
            [DeviceModelProfileListFields.ManufacturerName] = "f.name",
            [DeviceModelProfileListFields.Standard] = "p.standard",
        },
        searchColumns: ["m.name", "f.name"],
        tieBreaker: "p.id");

    public async Task<Versioned<DeviceModelProfileQueryResponse>?> GetDeviceModelProfileById(
        DeviceModelProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $"""
            SELECT {DetailColumns},
                   (SELECT count(*)::int FROM dc.device_profile d
                    WHERE d.device_model_id = p.device_model_id AND d.deleted_at_utc IS NULL) AS deviceCount,
                   m.manufacturer_id AS manufacturerId,
                   p.row_version AS rowVersion
            FROM dc.device_model_profile p
            {Joins}
            WHERE p.id = @Id AND p.deleted_at_utc IS NULL;
            """;

        IEnumerable<Versioned<DeviceModelProfileQueryResponse>> rows =
            await connection.QueryAsync<DeviceModelProfileQueryResponse, Guid, Versioned<DeviceModelProfileQueryResponse>>(
                query,
                (profile, rowVersion) => new Versioned<DeviceModelProfileQueryResponse>(profile, RowVersion.Create(rowVersion)),
                new { Id = id.Value },
                splitOn: "rowVersion");

        return rows.SingleOrDefault();
    }

    public async Task<Versioned<DeviceModelConnectionResponse>?> GetDeviceModelProfileByModel(
        Guid dmDeviceModelId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // The inheriting devices are the live device profiles on the model that lack an own value of a kind the model has a default
        // for. Only what its standard signs in with counts, the password or the keys: the other may be left from an earlier standard.
        const string query =
            $"""
            SELECT {DetailColumns},
                   (SELECT count(*)::int FROM dc.device_profile d
                    WHERE d.device_model_id = p.device_model_id AND d.deleted_at_utc IS NULL) AS deviceCount,
                   m.manufacturer_id AS manufacturerId,
                   (SELECT count(*)::int FROM dc.device_profile d
                    WHERE d.device_model_id = p.device_model_id AND d.deleted_at_utc IS NULL
                      AND CASE WHEN p.standard = ANY(@PasswordStandards)
                               THEN p.password IS NOT NULL AND d.password IS NULL
                               ELSE (p.encryption_key IS NOT NULL AND d.encryption_key IS NULL)
                                    OR (p.authentication_key IS NOT NULL AND d.authentication_key IS NULL)
                                    OR (p.master_key IS NOT NULL AND d.master_key IS NULL) END) AS inheritingDeviceCount,
                   p.row_version AS rowVersion
            FROM dc.device_model_profile p
            {Joins}
            WHERE p.device_model_id = @ModelId AND p.deleted_at_utc IS NULL;
            """;

        IEnumerable<ProfileRow> rows = await connection.QueryAsync<DeviceModelProfileQueryResponse, int, Guid, ProfileRow>(
            query,
            (profile, inheriting, rowVersion) => new ProfileRow(profile, inheriting, rowVersion),
            new { ModelId = dmDeviceModelId, PasswordStandards = standards.CodesSigningInWith(DeviceSignIn.Password).ToArray() },
            splitOn: "inheritingDeviceCount,rowVersion");

        ProfileRow? one = rows.SingleOrDefault();

        if (one is null)
        {
            return null;
        }

        // The model's live firmware versions (the copy, tombstones left out), the connection profile each one has on this model profile
        // and the size and source of its object list (none: null; the version is live, so a list it has is shown).
        const string firmwareQuery =
            """
            SELECT f.firmware_version_id AS firmwareVersionId, f.version AS version,
                   fc.connection_profile_id AS connectionProfileId, c.name AS connectionProfileName,
                   CASE WHEN l.firmware_version_id IS NULL THEN NULL
                        ELSE (SELECT count(*)::int FROM dc.firmware_cosem_object o WHERE o.firmware_version_id = f.firmware_version_id) END AS objectCount,
                   l.source AS objectListSource
            FROM dc.firmware_version f
            LEFT JOIN dc.device_model_profile_firmware_connection fc
                   ON fc.device_model_profile_id = @ProfileId AND fc.firmware_version_id = f.firmware_version_id
            LEFT JOIN dc.connection_profile c ON c.id = fc.connection_profile_id
            LEFT JOIN dc.firmware_object_list l ON l.firmware_version_id = f.firmware_version_id
            WHERE f.device_model_id = @ModelId AND f.removed_at_utc IS NULL
            ORDER BY f.version, f.firmware_version_id;
            """;

        IReadOnlyList<FirmwareConnectionItem> firmwares =
            [.. await connection.QueryAsync<FirmwareConnectionItem>(firmwareQuery, new { ProfileId = one.Profile.Id, ModelId = dmDeviceModelId })];

        return new Versioned<DeviceModelConnectionResponse>(
            new DeviceModelConnectionResponse(one.Profile, one.Inheriting, firmwares), RowVersion.Create(one.RowVersion));
    }

    private sealed record ProfileRow(DeviceModelProfileQueryResponse Profile, int Inheriting, Guid RowVersion);

    public async Task<ListQueryResponse<GetDeviceModelProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        string queries =
            $"""
            SELECT count(*)
            FROM dc.device_model_profile p
            {Joins}
            WHERE p.deleted_at_utc IS NULL{criteria.Where};

            SELECT {Columns}
            FROM dc.device_model_profile p
            {Joins}
            WHERE p.deleted_at_utc IS NULL{criteria.Where}
            {criteria.OrderBy}
            LIMIT @PageSize OFFSET @Offset;
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetDeviceModelProfileListItem> list = [.. await res.ReadAsync<GetDeviceModelProfileListItem>()];

        return new ListQueryResponse<GetDeviceModelProfileListItem>(list, count);
    }

    public async Task<AuditInfo?> GetDeviceModelProfileAuditAsync(DeviceModelProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM dc.device_model_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }
}
