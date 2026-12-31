using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The meter directory over <c>dc</c>. A singleton the listener calls from its connections, so every call opens its own DI
/// scope (and with it its own <c>DbContext</c>), as a request would. Soft deletion's query filter keeps retired profiles out.
/// </summary>
internal sealed partial class EfDeviceDirectory(
    IServiceScopeFactory scopes,
    DeviceStandardRegistry standards,
    IOptions<ConnectorListenerOptions> options,
    ILogger<EfDeviceDirectory> logger) : IDeviceDirectory
{
    public async Task<DeviceEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(systemTitle);

        if (systemTitle.Length != SystemTitle.Length)
        {
            return null;
        }

        var title = new SystemTitle(systemTitle);

        using IServiceScope scope = scopes.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();

        // The id first, without the key columns: if the keys cannot be unprotected, the log can still name the profile.
        DeviceProfileId? id = await context.Set<DeviceProfile>()
            .Where(p => p.SystemTitle == title)
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);

        // A title that a device kept from before it signed in with a password does not identify it.
        return id is not null && await LoadReadyAsync(context, id, cancellationToken) is { Password: null } endpoint ? endpoint : null;
    }

    public async Task<DeviceEndpoint?> FindReadyByNameAsync(string logicalDeviceName, CancellationToken cancellationToken)
    {
        var name = new LogicalDeviceName(logicalDeviceName);

        using IServiceScope scope = scopes.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();

        DeviceProfileId? id = await context.Set<DeviceProfile>()
            .Where(p => p.LogicalDeviceName == name && p.GatewayDeviceId == null)
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);

        return id is not null && await LoadReadyAsync(context, id, cancellationToken) is { Password: not null, Route: null } endpoint ? endpoint : null;
    }

    public async Task<DeviceEndpoint?> FindByProfileAsync(Guid profileId, CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();

        return await LoadReadyAsync(scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>(), new DeviceProfileId(profileId), cancellationToken);
    }

    public async Task<bool> IsBehindGatewayAsync(byte[] systemTitle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(systemTitle);

        if (systemTitle.Length != SystemTitle.Length)
        {
            return false;
        }

        var title = new SystemTitle(systemTitle);

        using IServiceScope scope = scopes.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<DeviceProfile>()
            .AnyAsync(p => p.SystemTitle == title && p.GatewayDeviceId != null, cancellationToken);
    }

    public async Task<bool> IsBehindGatewayAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var id = new DeviceProfileId(profileId);

        using IServiceScope scope = scopes.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<DeviceProfile>()
            .AnyAsync(p => p.Id == id && p.GatewayDeviceId != null, cancellationToken);
    }

    /// <summary>The endpoint of a live Ready profile, or null when there is none or it cannot be used (logged when a setting is at fault).</summary>
    private async Task<DeviceEndpoint?> LoadReadyAsync(IDeviceCommunicationDbContext context, DeviceProfileId id, CancellationToken cancellationToken)
    {
        DeviceProfile? profile;
        DeviceModelProfile? model;
        SigningGateway? gateway;
        try
        {
            profile = await context.Set<DeviceProfile>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
            if (profile is not { Status: DeviceProfileStatus.Ready })
            {
                return null;
            }

            model = await FindModelAsync(context, profile, cancellationToken);
            gateway = await FindSigningGatewayAsync(context, profile, cancellationToken);
        }
        catch (Exception ex) when (ex is CryptographicException || ex.InnerException is CryptographicException)
        {
            // The key converter unprotects while a row materializes. The model's default keys are part of the device's effective
            // keys, and the password of a gateway that signs in is what its meters are reached with, so a key ring that cannot
            // read one of these rows refuses this device, and only this one.
            LogKeysUnreadable(logger, id.Value);
            return null;
        }

        IDeviceStandard standard = standards.GetOrGeneric(model?.Standard);
        // Readiness asks for the address too. Without one the meter cannot be reached, and must not look like a direct one. A DCU
        // that signs in with a password is reached on its own connection only.
        if (profile.GatewayDeviceId is not null && (profile.GatewayPhysicalAddress is null || standard.SignIn == DeviceSignIn.Password))
        {
            return null;
        }

        GatewayRoute? route = await FindRouteAsync(context, profile, cancellationToken);
        Credentials? credentials = CredentialsOf(profile, model, standard, gateway);
        if (credentials is null && gateway is null && route is { IsGatewayKnown: false })
        {
            // It needed no keys while its gateway signed in for it. Nothing is sent without the gateway, so it is still told apart.
            credentials = new Credentials([], [], null);
        }

        if (credentials is null)
        {
            return null;
        }

        ConnectionProfile? settings = await FindSettingsAsync(context, profile, model, cancellationToken);
        if (settings is null)
        {
            LogConnectionProfileMissing(logger, id.Value);
            return null;
        }

        // The gateway signs in for its meter, so as its own client.
        ConnectionProfile? signInSettings = gateway is null ? settings : await FindSettingsAsync(context, gateway.Profile, gateway.Model, cancellationToken);
        if (signInSettings is null)
        {
            LogConnectionProfileMissing(logger, gateway!.Profile.Id.Value);
            return null;
        }

        return new DeviceEndpoint(
            profile.Id.Value,
            profile.LogicalDeviceName!.Value,
            credentials.EncryptionKey,
            credentials.AuthenticationKey,
            signInSettings.ClientSap.Value,
            settings.ClientSystemTitle.Value,
            settings.SecurityPolicy.Value,
            TimeSpan.FromSeconds(options.Value.IdentificationTimeoutSeconds),
            TimeSpan.FromSeconds(settings.ResponseTimeout.Value),
            settings.MaxPduSize.Value,
            standard.FirmwareObis,
            standard.ForGatewaysOnly || await IsGatewayAsync(context, profile, cancellationToken),
            // A DCU that signs in for its meters has one sign-in for them all, so one request at a time.
            credentials.Password is null ? settings.MaxParallelAssociations.Value : 1,
            route,
            credentials.Password,
            settings.ClockTimeZone?.Value);
    }

    private static async Task<DeviceModelProfile?> FindModelAsync(IDeviceCommunicationDbContext context, DeviceProfile profile, CancellationToken cancellationToken)
        => profile.DeviceModelId is { } modelId
            ? await context.Set<DeviceModelProfile>().AsNoTracking().SingleOrDefaultAsync(m => m.DeviceModelId == modelId, cancellationToken)
            : null;

    /// <summary>
    /// The gateway this meter is under, when that signs in with a password and so for the meter too; else null. Its standard is
    /// asked for first, without the key columns: any other gateway's keys are not needed, so unreadable ones must not refuse the meter.
    /// </summary>
    private async Task<SigningGateway?> FindSigningGatewayAsync(IDeviceCommunicationDbContext context, DeviceProfile profile, CancellationToken cancellationToken)
    {
        if (profile.GatewayDeviceId is not { } gatewayId)
        {
            return null;
        }

        DeviceStandardCode? standard = await context.Set<DeviceProfile>()
            .Where(p => p.DeviceId == gatewayId)
            .Join(context.Set<DeviceModelProfile>(), p => p.DeviceModelId, m => m.DeviceModelId, (_, m) => (DeviceStandardCode?)m.Standard)
            .SingleOrDefaultAsync(cancellationToken);
        if (standard is not { } code || standards.Get(code).SignIn != DeviceSignIn.Password)
        {
            return null;
        }

        DeviceProfile? gateway = await context.Set<DeviceProfile>().AsNoTracking().SingleOrDefaultAsync(p => p.DeviceId == gatewayId, cancellationToken);

        return gateway is null ? null : new SigningGateway(gateway, await FindModelAsync(context, gateway, cancellationToken));
    }

    /// <summary>What the device is signed in to with; null when any of it is missing.</summary>
    private static Credentials? CredentialsOf(DeviceProfile profile, DeviceModelProfile? model, IDeviceStandard standard, SigningGateway? gateway)
    {
        if (gateway is not null || standard.SignIn == DeviceSignIn.Password)
        {
            DevicePassword? password = gateway is null ? profile.EffectivePassword(model) : gateway.Profile.EffectivePassword(gateway.Model);

            return password is null ? null : new Credentials([], [], Encoding.ASCII.GetBytes(password.Value));
        }

        return profile.EffectiveKey(DeviceKeyKind.Encryption, model) is { } encryption
            && profile.EffectiveKey(DeviceKeyKind.Authentication, model) is { } authentication
                ? new Credentials(encryption.Value, authentication.Value, null)
                : null;
    }

    private sealed class SigningGateway(DeviceProfile profile, DeviceModelProfile? model)
    {
        public DeviceProfile Profile => profile;
        public DeviceModelProfile? Model => model;
    }

    // A class, not a record: nothing may print it.
    private sealed class Credentials(byte[] encryptionKey, byte[] authenticationKey, byte[]? password)
    {
        public byte[] EncryptionKey => encryptionKey;
        public byte[] AuthenticationKey => authenticationKey;
        public byte[]? Password => password;
    }

    /// <summary>
    /// The device's own connection profile, else the one for the expected firmware, else the model's, else the record marked
    /// default. What the meter reports is not read: the expected firmware's copy is.
    /// </summary>
    private static async Task<ConnectionProfile?> FindSettingsAsync(
        IDeviceCommunicationDbContext context, DeviceProfile profile, DeviceModelProfile? model, CancellationToken cancellationToken)
    {
        FirmwareVersion? expectedFirmware = profile.ExpectedFirmwareId is { } expectedId
            ? await context.Set<FirmwareVersion>().AsNoTracking().SingleOrDefaultAsync(f => f.FirmwareVersionId == expectedId, cancellationToken)
            : null;
        ConnectionProfileId? settingsId = profile.EffectiveConnectionProfileId(model, expectedFirmware);

        return settingsId is null
            ? await context.Set<ConnectionProfile>().AsNoTracking().SingleOrDefaultAsync(s => s.IsDefault, cancellationToken)
            : await context.Set<ConnectionProfile>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == settingsId, cancellationToken);
    }

    /// <summary>By the copy of the device's model. One that has not arrived counts as a meter model, as everywhere here.</summary>
    private static async Task<bool> IsGatewayAsync(IDeviceCommunicationDbContext context, DeviceProfile profile, CancellationToken cancellationToken)
        => profile.DeviceModelId is { } modelId
            && await context.Set<DeviceModel>().AnyAsync(m => m.DeviceModelId == modelId && m.Kind == DeviceKind.Gateway, cancellationToken);

    /// <summary>Null for a device under no gateway. A gateway with no live profile here leaves the route with an empty name.</summary>
    private static async Task<GatewayRoute?> FindRouteAsync(IDeviceCommunicationDbContext context, DeviceProfile profile, CancellationToken cancellationToken)
    {
        if (profile.GatewayDeviceId is not { } gatewayId)
        {
            return null;
        }

        LogicalDeviceName? gatewayName = await context.Set<DeviceProfile>()
            .Where(p => p.DeviceId == gatewayId)
            .Select(p => p.LogicalDeviceName)
            .SingleOrDefaultAsync(cancellationToken);

        return new GatewayRoute(gatewayName?.Value ?? string.Empty, profile.GatewayNetworkId!.Value, profile.GatewayPhysicalAddress!.Value);
    }

    /// <summary>The age is measured on the database's clock.</summary>
    public async Task<IReadOnlyList<GatewayMeterToRead>> ListMetersToReadAsync(Guid gatewayProfileId, TimeSpan age, CancellationToken cancellationToken)
    {
        const string query =
            """
            SELECT m.id, m.logical_device_name AS logicalDeviceName, m.gateway_network_id AS networkId, m.gateway_physical_address AS physicalAddress
            FROM dc.device_profile g
            JOIN dc.device_profile m ON m.gateway_device_id = g.device_id AND m.deleted_at_utc IS NULL
            WHERE g.id = @GatewayProfileId AND g.deleted_at_utc IS NULL
              AND m.status = 'Ready' AND m.gateway_physical_address IS NOT NULL
              AND (m.last_read_at_utc IS NULL OR m.last_read_at_utc < now() - make_interval(secs => @AgeSeconds))
            ORDER BY m.last_read_at_utc NULLS FIRST, m.id;
            """;

        using IServiceScope scope = scopes.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        IEnumerable<MeterToReadRow> rows = await connection.QueryAsync<MeterToReadRow>(
            new CommandDefinition(query, new { GatewayProfileId = gatewayProfileId, AgeSeconds = age.TotalSeconds }, cancellationToken: cancellationToken));

        return [.. rows.Select(row => new GatewayMeterToRead(row.Id, row.LogicalDeviceName, (byte)row.NetworkId, row.PhysicalAddress))];
    }

    private sealed record MeterToReadRow(Guid Id, string LogicalDeviceName, short NetworkId, byte[] PhysicalAddress);

    /// <summary>
    /// One conditional UPDATE, accepting any counter (0 included) when none was accepted yet: of two connections presenting the same counter, Postgres lets exactly one change the row, and
    /// the other re-reads it under the row lock and matches nothing.
    /// </summary>
    public async Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken)
    {
        var id = new DeviceProfileId(profileId);

        using IServiceScope scope = scopes.CreateScope();
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();

        int changed = await context.Set<DeviceProfile>()
            .Where(p => p.Id == id && (p.HighestPushCounter == null || p.HighestPushCounter < counter))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.HighestPushCounter, counter), cancellationToken);

        return changed == 1;
    }

    public async Task RecordReadAsync(Guid profileId, DeviceReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);

        using IServiceScope scope = scopes.CreateScope();
        DeviceProfile? profile = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>()
            .GetAsync(new DeviceProfileId(profileId), cancellationToken);
        if (profile is null)
        {
            // Retired between the push and the read: the device is gone, so the read is not published.
            LogRetiredBeforeRecord(logger, profileId);
            return;
        }

        profile.RecordRead(new DeviceReadValues(reading.MeterClock, reading.SerialNumber, reading.EnergyWh), reading.ReadAtUtc.UtcDateTime);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// One save: the read time always, and the outbox row for <c>dc.device.firmware-reported.v1</c> only when the profile says
    /// the text is new or changed. The text itself is never logged; it is a version, but the log names the profile only.
    /// </summary>
    public async Task RecordFirmwareAsync(Guid profileId, string raw, DateTimeOffset readAtUtc, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(raw);

        using IServiceScope scope = scopes.CreateScope();
        DeviceProfile? profile = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>()
            .GetAsync(new DeviceProfileId(profileId), cancellationToken);
        if (profile is null)
        {
            LogRetiredBeforeFirmware(logger, profileId);
            return;
        }

        profile.ReportFirmware(raw, readAtUtc.UtcDateTime);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(EventName = "device-communication.keys.unreadable", Level = LogLevel.Error,
        Message = "device-communication.keys.unreadable: the keys of device profile {ProfileId} cannot be unprotected with this host's key ring; the device is refused.")]
    private static partial void LogKeysUnreadable(ILogger logger, Guid profileId);

    [LoggerMessage(EventName = "device-communication.connection-profile.missing", Level = LogLevel.Warning,
        Message = "device-communication.connection-profile.missing: device profile {ProfileId} names no connection profile, nor does its model, and none is the default; the device is refused.")]
    private static partial void LogConnectionProfileMissing(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device profile {ProfileId} was retired before its firmware was recorded; it is not published.")]
    private static partial void LogRetiredBeforeFirmware(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device profile {ProfileId} was retired before its read was recorded; the read is not published.")]
    private static partial void LogRetiredBeforeRecord(ILogger logger, Guid profileId);
}
