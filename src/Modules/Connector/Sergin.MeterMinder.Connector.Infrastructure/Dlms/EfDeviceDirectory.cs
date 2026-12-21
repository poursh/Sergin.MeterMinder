using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Infrastructure.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The meter directory over <c>cn</c>. A singleton the listener calls from its connections, so every call opens its own DI
/// scope (and with it its own <c>DbContext</c>), as a request would. Soft deletion's query filter keeps retired profiles out.
/// </summary>
internal sealed partial class EfDeviceDirectory(
    IServiceScopeFactory scopes,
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
        IConnectorDbContext context = scope.ServiceProvider.GetRequiredService<IConnectorDbContext>();

        // The id first, without the key columns: if the keys cannot be unprotected, the log can still name the profile.
        DeviceProfileId? id = await context.Set<DeviceProfile>()
            .Where(p => p.SystemTitle == title)
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (id is null)
        {
            return null;
        }

        DeviceProfile profile;
        try
        {
            profile = await context.Set<DeviceProfile>().AsNoTracking().SingleAsync(p => p.Id == id, cancellationToken);
        }
        catch (Exception ex) when (ex is CryptographicException || ex.InnerException is CryptographicException)
        {
            // The key converter unprotects while the row materializes; a key ring that cannot read it refuses this meter only.
            LogKeysUnreadable(logger, id.Value);
            return null;
        }

        if (profile.Status != DeviceProfileStatus.Ready)
        {
            return null;
        }

        DeviceModelProfile? model = null;
        if (profile.DeviceModelId is not null)
        {
            try
            {
                model = await context.Set<DeviceModelProfile>().AsNoTracking()
                    .SingleOrDefaultAsync(m => m.DeviceModelId == profile.DeviceModelId, cancellationToken);
            }
            catch (Exception ex) when (ex is CryptographicException || ex.InnerException is CryptographicException)
            {
                // The model's default keys are part of this device's effective keys; the device is the one refused.
                LogKeysUnreadable(logger, id.Value);
                return null;
            }
        }

        DeviceKey? encryptionKey = profile.EffectiveKey(DeviceKeyKind.Encryption, model);
        DeviceKey? authenticationKey = profile.EffectiveKey(DeviceKeyKind.Authentication, model);
        if (encryptionKey is null || authenticationKey is null)
        {
            return null;
        }

        // Own, else the one for the expected firmware, else the model's, else the record marked default. What the meter reports
        // is not read: the expected firmware's copy is.
        FirmwareVersion? expectedFirmware = profile.ExpectedFirmwareId is { } expectedId
            ? await context.Set<FirmwareVersion>().AsNoTracking().SingleOrDefaultAsync(f => f.FirmwareVersionId == expectedId, cancellationToken)
            : null;
        ConnectionProfileId? settingsId = profile.EffectiveConnectionProfileId(model, expectedFirmware);
        ConnectionProfile? settings = settingsId is null
            ? await context.Set<ConnectionProfile>().AsNoTracking().SingleOrDefaultAsync(s => s.IsDefault, cancellationToken)
            : await context.Set<ConnectionProfile>().AsNoTracking().SingleOrDefaultAsync(s => s.Id == settingsId, cancellationToken);
        if (settings is null)
        {
            LogConnectionProfileMissing(logger, id.Value);
            return null;
        }

        return new DeviceEndpoint(
            profile.Id.Value,
            profile.LogicalDeviceName!.Value,
            encryptionKey.Value,
            authenticationKey.Value,
            settings.ClientSap.Value,
            settings.ClientSystemTitle.Value,
            settings.SecurityPolicy.Value,
            TimeSpan.FromSeconds(options.Value.IdentificationTimeoutSeconds),
            TimeSpan.FromSeconds(settings.ResponseTimeout.Value),
            settings.MaxPduSize.Value,
            DeviceStandards.Get(model?.Standard ?? DeviceStandardCode.Generic).FirmwareObis);
    }

    /// <summary>
    /// One conditional UPDATE, accepting any counter (0 included) when none was accepted yet: of two connections presenting the same counter, Postgres lets exactly one change the row, and
    /// the other re-reads it under the row lock and matches nothing.
    /// </summary>
    public async Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken)
    {
        var id = new DeviceProfileId(profileId);

        using IServiceScope scope = scopes.CreateScope();
        IConnectorDbContext context = scope.ServiceProvider.GetRequiredService<IConnectorDbContext>();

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
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// One save: the read time always, and the outbox row for <c>cn.device.firmware-reported.v1</c> only when the profile says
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
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(EventName = "connector.keys.unreadable", Level = LogLevel.Error,
        Message = "connector.keys.unreadable: the keys of device profile {ProfileId} cannot be unprotected with this host's key ring; the device is refused.")]
    private static partial void LogKeysUnreadable(ILogger logger, Guid profileId);

    [LoggerMessage(EventName = "connector.connection-profile.missing", Level = LogLevel.Warning,
        Message = "connector.connection-profile.missing: device profile {ProfileId} names no connection profile, nor does its model, and none is the default; the device is refused.")]
    private static partial void LogConnectionProfileMissing(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device profile {ProfileId} was retired before its firmware was recorded; it is not published.")]
    private static partial void LogRetiredBeforeFirmware(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device profile {ProfileId} was retired before its read was recorded; the read is not published.")]
    private static partial void LogRetiredBeforeRecord(ILogger logger, Guid profileId);
}
