using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.MeterMinder.Connector.Domain.MeterProfiles;
using Sergin.MeterMinder.Connector.Infrastructure.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// The meter directory over <c>cn</c>. A singleton the listener calls from its connections, so every call opens its own DI
/// scope (and with it its own <c>DbContext</c>), as a request would. Soft deletion's query filter keeps retired profiles out.
/// </summary>
internal sealed partial class EfMeterDirectory(
    IServiceScopeFactory scopes,
    IOptions<ConnectorListenerOptions> options,
    ILogger<EfMeterDirectory> logger) : IMeterDirectory
{
    public async Task<MeterEndpoint?> FindReadyAsync(byte[] systemTitle, CancellationToken cancellationToken)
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
        MeterProfileId? id = await context.Set<MeterProfile>()
            .Where(p => p.SystemTitle == title)
            .Select(p => p.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (id is null)
        {
            return null;
        }

        MeterProfile profile;
        try
        {
            profile = await context.Set<MeterProfile>().AsNoTracking().SingleAsync(p => p.Id == id, cancellationToken);
        }
        catch (Exception ex) when (ex is CryptographicException || ex.InnerException is CryptographicException)
        {
            // The key converter unprotects while the row materializes; a key ring that cannot read it refuses this meter only.
            LogKeysUnreadable(logger, id.Value);
            return null;
        }

        if (profile.Status != MeterProfileStatus.Ready)
        {
            return null;
        }

        ConnectionSettings? settings = await context.Set<ConnectionSettings>().AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == profile.ConnectionSettingsId, cancellationToken);
        if (settings is null)
        {
            return null;
        }

        return new MeterEndpoint(
            profile.Id.Value,
            profile.LogicalDeviceName!.Value,
            profile.EncryptionKey!.Value,
            profile.AuthenticationKey!.Value,
            settings.ClientSap.Value,
            settings.ClientSystemTitle.Value,
            settings.SecurityPolicy.Value,
            TimeSpan.FromSeconds(options.Value.IdentificationTimeoutSeconds),
            TimeSpan.FromSeconds(settings.ResponseTimeout.Value),
            settings.MaxPduSize.Value);
    }

    /// <summary>
    /// One conditional UPDATE, accepting any counter (0 included) when none was accepted yet: of two connections presenting the same counter, Postgres lets exactly one change the row, and
    /// the other re-reads it under the row lock and matches nothing.
    /// </summary>
    public async Task<bool> TryAcceptPushCounterAsync(Guid profileId, uint counter, CancellationToken cancellationToken)
    {
        var id = new MeterProfileId(profileId);

        using IServiceScope scope = scopes.CreateScope();
        IConnectorDbContext context = scope.ServiceProvider.GetRequiredService<IConnectorDbContext>();

        int changed = await context.Set<MeterProfile>()
            .Where(p => p.Id == id && (p.HighestPushCounter == null || p.HighestPushCounter < counter))
            .ExecuteUpdateAsync(set => set.SetProperty(p => p.HighestPushCounter, counter), cancellationToken);

        return changed == 1;
    }

    public async Task RecordReadAsync(Guid profileId, MeterReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);

        using IServiceScope scope = scopes.CreateScope();
        MeterProfile? profile = await scope.ServiceProvider.GetRequiredService<IMeterProfileRepository>()
            .GetAsync(new MeterProfileId(profileId), cancellationToken);
        if (profile is null)
        {
            // Retired between the push and the read: the device is gone, so the read is not published.
            LogRetiredBeforeRecord(logger, profileId);
            return;
        }

        profile.RecordRead(new MeterReadValues(reading.MeterClock, reading.SerialNumber, reading.EnergyWh), reading.ReadAtUtc.UtcDateTime);
        await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(EventName = "connector.keys.unreadable", Level = LogLevel.Error,
        Message = "connector.keys.unreadable: the keys of meter profile {ProfileId} cannot be unprotected with this host's key ring; the meter is refused.")]
    private static partial void LogKeysUnreadable(ILogger logger, Guid profileId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Meter profile {ProfileId} was retired before its read was recorded; the read is not published.")]
    private static partial void LogRetiredBeforeRecord(ILogger logger, Guid profileId);
}
