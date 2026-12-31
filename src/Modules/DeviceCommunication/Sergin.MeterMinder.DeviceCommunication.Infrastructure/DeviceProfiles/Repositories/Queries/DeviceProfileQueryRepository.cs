using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using System.Data.Common;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetGatewayAddresses;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.FirmwareObjectLists;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Queries;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceProfiles.Repositories.Queries;

// The key and password columns are never selected: each read says only where one comes from (own, the model's default, or nowhere).
// Every read filters deleted_at_utc IS NULL (raw SQL is not reached by EF's soft-delete filter); the connection profile is a
// LEFT JOIN that reads the record's name whether or not it is deleted, since a profile may still point at one. The list and
// the detail both read the effective connection profile (own, else the live model profile's, else the default record) and
// where each value comes from. Status and pending reason are the stored columns DeviceProfileReadiness wrote: no rule here. The device, model and manufacturer come from
// the copy of DeviceManagement's names by LEFT JOINs: a profile whose device or model the copy lacks is still read, with
// DM's id as the device text and no model; a removed model keeps its row, so its name still shows.
internal sealed class DeviceProfileQueryRepository(IDbConnectionFactory connectionFactory, DeviceStandardRegistry standards) : IDeviceProfileAllQueryRepository
{
    /// <summary>The stored <see cref="DeviceProfile.Status"/>, which <c>DeviceProfileReadiness</c> sets in C#.</summary>
    private const string StatusSql = "p.status";

    // The effective connection profile: the device's own, else the one its live model profile names for its expected firmware
    // (ef: the expected version's copy, live only, so an uncopied or removed one falls through; fc: that version's override on
    // the model profile), else the model profile's, else the live default record. The list and the detail read it the same
    // way, and it mirrors DeviceProfile.ResolveConnection, which the listener follows. The reported firmware is not read.
    private const string EffectiveJoins =
        """
        LEFT JOIN dc.device_model_profile mp ON mp.device_model_id = p.device_model_id AND mp.deleted_at_utc IS NULL
        LEFT JOIN dc.firmware_version ef ON ef.firmware_version_id = p.expected_firmware_id AND ef.removed_at_utc IS NULL
        LEFT JOIN dc.device_model_profile_firmware_connection fc
               ON fc.device_model_profile_id = mp.id AND fc.firmware_version_id = ef.firmware_version_id
        LEFT JOIN dc.connection_profile dp ON dp.is_default AND dp.deleted_at_utc IS NULL
        LEFT JOIN dc.connection_profile s ON s.id = coalesce(p.connection_profile_id, fc.connection_profile_id, mp.connection_profile_id, dp.id)
        """;

    private const string ConnectionProfileSourceSql =
        """
        CASE WHEN p.connection_profile_id IS NOT NULL THEN 'Own'
             WHEN fc.connection_profile_id IS NOT NULL THEN 'FromFirmware'
             WHEN mp.connection_profile_id IS NOT NULL THEN 'FromModel'
             WHEN dp.id IS NOT NULL THEN 'Default'
             ELSE 'NotSet' END
        """;

    private const string ConnectionProfileFirmwareVersionSql =
        "CASE WHEN p.connection_profile_id IS NULL AND fc.connection_profile_id IS NOT NULL THEN ef.version END";

    private const string DeviceIdTextSql = "coalesce(d.device_id_text, p.device_id::text)";

    private const string EncryptionKeySourceSql =
        "CASE WHEN p.encryption_key IS NOT NULL THEN 'Own' WHEN mp.encryption_key IS NOT NULL THEN 'FromModel' ELSE 'NotSet' END";

    private const string AuthenticationKeySourceSql =
        "CASE WHEN p.authentication_key IS NOT NULL THEN 'Own' WHEN mp.authentication_key IS NOT NULL THEN 'FromModel' ELSE 'NotSet' END";

    private const string MasterKeySourceSql =
        "CASE WHEN p.master_key IS NOT NULL THEN 'Own' WHEN mp.master_key IS NOT NULL THEN 'FromModel' ELSE 'NotSet' END";

    private const string PasswordSourceSql =
        "CASE WHEN p.password IS NOT NULL THEN 'Own' WHEN mp.password IS NOT NULL THEN 'FromModel' ELSE 'NotSet' END";

    // The gateway (gp, of PresenceJoins) signs in for its meters when its live model profile's standard signs in with a password, the rule
    // DeviceProfileReassessor judges the meters by.
    private const string GatewaySignInJoin =
        "LEFT JOIN dc.device_model_profile gmp ON gmp.device_model_id = gp.device_model_id AND gmp.deleted_at_utc IS NULL";

    private const string CopyJoins =
        """
        LEFT JOIN dc.device d ON d.device_id = p.device_id
        LEFT JOIN dc.device_model m ON m.device_model_id = d.device_model_id
        LEFT JOIN dc.manufacturer f ON f.manufacturer_id = m.manufacturer_id
        """;

    // A device is connected while its Connector renews its row (dc.device_presence); 45 seconds without that and the row says
    // nothing. A meter under a gateway has its gateway's state only: a socket of its own is not used.
    private const string PresenceJoins =
        """
        LEFT JOIN dc.device_presence op ON op.device_profile_id = p.id AND op.last_seen_at_utc > now() - interval '45 seconds'
        LEFT JOIN dc.device_profile gp ON gp.device_id = p.gateway_device_id AND gp.deleted_at_utc IS NULL
        LEFT JOIN dc.device_presence gpr ON gpr.device_profile_id = gp.id AND gpr.last_seen_at_utc > now() - interval '45 seconds'
        """;

    private const string PresenceColumns =
        """
        CASE WHEN p.gateway_device_id IS NULL THEN op.connected_at_utc END AS connectedSinceUtc,
        CASE WHEN p.gateway_device_id IS NOT NULL THEN gpr.device_profile_id IS NOT NULL END AS gatewayConnected
        """;

    private const string Columns =
        $"""
        p.id, {DeviceIdTextSql} AS deviceIdText, m.name AS modelName, f.name AS manufacturerName,
        p.logical_device_name AS logicalDeviceName, upper(encode(p.system_title, 'hex')) AS systemTitleHex,
        s.name AS connectionProfileName, {ConnectionProfileSourceSql} AS connectionProfileSource,
        {ConnectionProfileFirmwareVersionSql} AS connectionProfileFirmwareVersion,
        {StatusSql} AS status, p.pending_reason AS pendingReason,
        {EncryptionKeySourceSql} AS encryptionKeySource, {AuthenticationKeySourceSql} AS authenticationKeySource,
        {MasterKeySourceSql} AS masterKeySource,
        {ObjectListStateSql.State} AS objectListState
        """;

    private static readonly ListQueryColumns ListColumns = new(
        DeviceProfileListFields.Set,
        new Dictionary<string, string>
        {
            [DeviceProfileListFields.DeviceIdText] = DeviceIdTextSql,
            [DeviceProfileListFields.ModelName] = "m.name",
            [DeviceProfileListFields.LogicalDeviceName] = "p.logical_device_name",
            [DeviceProfileListFields.Status] = StatusSql,
            [DeviceProfileListFields.ExpectedFirmwareId] = "p.expected_firmware_id",
            [DeviceProfileListFields.ObjectListDiffers] = $"(CASE WHEN ({ObjectListStateSql.State}) = 'Differs' THEN 'true' ELSE 'false' END)",
        },
        searchColumns: [DeviceIdTextSql, "p.logical_device_name", "m.name", "upper(encode(p.system_title, 'hex'))"],
        tieBreaker: "p.id");

    // The detail shows where each value comes from: the device's own, its live model profile's, or (for the connection
    // profile only) the record marked default. Display only: readiness is DeviceProfileReadiness's, stored in status.
    private const string DetailSelect =
        $"""
        SELECT p.id, p.device_id AS deviceId, {DeviceIdTextSql} AS deviceIdText, m.name AS modelName,
               f.name AS manufacturerName, coalesce(mp.standard, 'generic') AS standard,
               p.logical_device_name AS logicalDeviceName, upper(encode(p.system_title, 'hex')) AS systemTitleHex,
               p.connection_profile_id AS connectionProfileId, s.id AS effectiveConnectionProfileId,
               s.name AS connectionProfileName, {ConnectionProfileSourceSql} AS connectionProfileSource,
               {StatusSql} AS status, p.pending_reason AS pendingReason,
               p.encryption_key IS NOT NULL AS encryptionKeySet, p.authentication_key IS NOT NULL AS authenticationKeySet,
               p.master_key IS NOT NULL AS masterKeySet,
               {EncryptionKeySourceSql} AS encryptionKeySource,
               {AuthenticationKeySourceSql} AS authenticationKeySource,
               {MasterKeySourceSql} AS masterKeySource,
               p.highest_push_counter AS highestPushCounter,
               p.last_read_at_utc AS lastReadAtUtc,
               {ConnectionProfileFirmwareVersionSql} AS connectionProfileFirmwareVersion,
               p.expected_firmware_id AS expectedFirmwareId, ef.version AS expectedFirmwareVersion,
               (p.expected_firmware_id IS NULL OR ef.firmware_version_id IS NOT NULL) AS expectedFirmwareCopied,
               p.reported_firmware AS reportedFirmware, p.reported_firmware_at_utc AS reportedFirmwareAtUtc,
               {ObjectListStateSql.State} AS objectListState,
               coalesce(m.kind, '{DeviceKindNames.Meter}') AS kind, p.gateway_device_id AS gatewayDeviceId,
               p.gateway_network_id AS gatewayNetworkId, upper(encode(p.gateway_physical_address, 'hex')) AS gatewayPhysicalAddress,
               s.max_parallel_associations AS maxParallelAssociations, {PresenceColumns},
               {PasswordSourceSql} AS passwordSource, coalesce(gmp.standard = ANY(@PasswordStandards), false) AS gatewaySignsIn,
               p.row_version AS rowVersion
        FROM dc.device_profile p
        {EffectiveJoins}
        {ObjectListStateSql.Joins}
        {CopyJoins}
        {PresenceJoins}
        {GatewaySignInJoin}
        """;

    public async Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileById(DeviceProfileId id, CancellationToken cancellationToken = default)
        => await ReadDetailAsync($"{DetailSelect}\nWHERE p.id = @Id AND p.deleted_at_utc IS NULL;", id.Value);

    public async Task<Versioned<DeviceProfileQueryResponse>?> GetDeviceProfileByDevice(Guid dmDeviceId, CancellationToken cancellationToken = default)
        => await ReadDetailAsync($"{DetailSelect}\nWHERE p.device_id = @Id AND p.deleted_at_utc IS NULL;", dmDeviceId);

    private async Task<Versioned<DeviceProfileQueryResponse>?> ReadDetailAsync(string query, Guid id)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        IEnumerable<Versioned<DeviceProfileQueryResponse>> rows =
            await connection.QueryAsync<DeviceProfileQueryResponse, GatewayColumns, Guid, Versioned<DeviceProfileQueryResponse>>(
                query,
                (profile, gateway, rowVersion) => new Versioned<DeviceProfileQueryResponse>(
                    profile with
                    {
                        Kind = gateway.Kind,
                        GatewayDeviceId = gateway.GatewayDeviceId,
                        GatewayNetworkId = (byte?)gateway.GatewayNetworkId,
                        GatewayPhysicalAddress = gateway.GatewayPhysicalAddress,
                        MaxParallelAssociations = gateway.MaxParallelAssociations,
                        ConnectedSinceUtc = gateway.ConnectedSinceUtc,
                        GatewayConnected = gateway.GatewayConnected,
                        PasswordSource = gateway.PasswordSource,
                        GatewaySignsIn = gateway.GatewaySignsIn,
                    },
                    RowVersion.Create(rowVersion)),
                new { Id = id, PasswordStandards = standards.CodesSigningInWith(DeviceSignIn.Password).ToArray() },
                splitOn: "kind,rowVersion");

        return rows.SingleOrDefault();
    }

    public async Task<ListQueryResponse<GetDeviceProfileListItem>> GetListAsync(ListQuery query, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        DynamicParameters parameters = new(new { PageSize = query.Paggination.Size.Value, Offset = query.Paggination.Skip });
        ListQuerySqlParts criteria = ListQuerySql.Apply(query, ListColumns, parameters);

        // The count needs the effective joins too, for the filters' ef; every join is to at most one row, so none changes the count.
        // The page is filtered, sorted and cut to its ids first: Columns holds the object list state, which would otherwise be
        // computed for every row OFFSET skips. The joins repeat outside under the same aliases, so the same ORDER BY applies again.
        string queries =
            $"""
            SELECT count(*)
            FROM dc.device_profile p
            {EffectiveJoins}
            {ObjectListStateSql.Joins}
            {CopyJoins}
            WHERE p.deleted_at_utc IS NULL{criteria.Where};

            SELECT {Columns}
            FROM (
                SELECT p.id
                FROM dc.device_profile p
                {EffectiveJoins}
                {ObjectListStateSql.Joins}
                {CopyJoins}
                WHERE p.deleted_at_utc IS NULL{criteria.Where}
                {criteria.OrderBy}
                LIMIT @PageSize OFFSET @Offset
            ) page
            JOIN dc.device_profile p ON p.id = page.id
            {EffectiveJoins}
            {ObjectListStateSql.Joins}
            {CopyJoins}
            {criteria.OrderBy};
            """;

        // The criteria text holds only ListColumns' expressions; every value is a parameter.
#pragma warning disable S2077
        GridReader res = await connection.QueryMultipleAsync(queries, parameters);
#pragma warning restore S2077

        int count = await res.ReadSingleAsync<int>();
        IReadOnlyCollection<GetDeviceProfileListItem> list = [.. await res.ReadAsync<GetDeviceProfileListItem>()];

        return new ListQueryResponse<GetDeviceProfileListItem>(list, count);
    }

    public async Task<IReadOnlyList<FirmwareVersionOption>> GetFirmwareVersionOptionsAsync(CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        // Live copies only (removed_at_utc IS NULL); the model's name comes from the copy by a LEFT JOIN, so a version whose model
        // the copy lacks is still offered, with no model name.
        const string query =
            """
            SELECT f.firmware_version_id AS id, f.version AS version, m.name AS modelName
            FROM dc.firmware_version f
            LEFT JOIN dc.device_model m ON m.device_model_id = f.device_model_id
            WHERE f.removed_at_utc IS NULL
            ORDER BY m.name COLLATE "C" NULLS LAST, f.version COLLATE "C", f.firmware_version_id;
            """;

        return [.. await connection.QueryAsync<FirmwareVersionOption>(query)];
    }

    public async Task<DevicePresenceQueryResponse?> GetDevicePresenceAsync(Guid dmDeviceId, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $"""
            SELECT p.gateway_device_id AS gatewayDeviceId, {PresenceColumns}
            FROM dc.device_profile p
            {PresenceJoins}
            WHERE p.device_id = @DmDeviceId AND p.deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<DevicePresenceQueryResponse>(query, new { DmDeviceId = dmDeviceId });
    }

    public async Task<IReadOnlyList<GatewayAddressRow>> GetGatewayAddressesAsync(
        Guid gatewayDeviceId, IReadOnlyCollection<Guid> deviceIds, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $"""
            SELECT p.id AS profileId, p.device_id AS deviceId, p.gateway_network_id AS networkId,
                   upper(encode(p.gateway_physical_address, 'hex')) AS physicalAddress, {StatusSql} AS status, p.row_version AS version
            FROM dc.device_profile p
            WHERE p.gateway_device_id = @GatewayDeviceId AND p.device_id = ANY(@DeviceIds) AND p.deleted_at_utc IS NULL;
            """;

        return
        [
            .. await connection.QueryAsync<GatewayAddressRow>(
                query, new { GatewayDeviceId = gatewayDeviceId, DeviceIds = deviceIds.ToArray() }),
        ];
    }

    public async Task<AuditInfo?> GetDeviceProfileAuditAsync(DeviceProfileId id, CancellationToken cancellationToken = default)
    {
        using DbConnection connection = await connectionFactory.CreateConnectionAsync();

        const string query =
            $$"""
            SELECT {{AuditColumns.SelectSql}}, {{ScopeColumns.UnscopedSelectSql}}
            FROM dc.device_profile
            WHERE id = @Id AND deleted_at_utc IS NULL;
            """;

        return await connection.QuerySingleOrDefaultAsync<AuditInfo>(query, new { Id = id.Value });
    }

    // The detail's columns the response holds as properties: Postgres has no one-byte number, and Dapper binds a constructor by
    // exact type.
    private sealed record GatewayColumns(
        string Kind, Guid? GatewayDeviceId, short? GatewayNetworkId, string? GatewayPhysicalAddress, int? MaxParallelAssociations,
        DateTime? ConnectedSinceUtc, bool? GatewayConnected, ValueSource PasswordSource, bool GatewaySignsIn);
}
