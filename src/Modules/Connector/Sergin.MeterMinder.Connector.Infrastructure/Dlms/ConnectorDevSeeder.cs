using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Development only (<see cref="ConnectorListenerExtensions.AddConnectorListener"/> registers it there, and only with a
/// <see cref="ConnectorDevSeedOptions.Count"/> above zero): before the listener opens, makes sure the live default connection
/// settings exist ("FID2 development", created when no record is the default) and that every name of the configured range has
/// a Ready profile on them. Idempotent by name: a name a live profile already uses is left as it is, keys included. Each
/// profile names the device id <see cref="ConnectorDevSeedOptions.DeviceIdOf"/> derives from its name, the id
/// <c>dev-seed.sql</c> gives the simulator's DeviceManagement devices, so the two meet in whichever order they are seeded.
/// </summary>
internal sealed partial class ConnectorDevSeeder(
    IServiceScopeFactory scopes,
    IOptions<ConnectorDevSeedOptions> options,
    ILogger<ConnectorDevSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ConnectorDevSeedOptions seed = options.Value;
        if (seed.Count <= 0)
        {
            return;
        }

        using IServiceScope scope = scopes.CreateScope();
        IConnectionProfileRepository settingsRepository = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        IConnectorUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>();

        ConnectionProfile? settings = await settingsRepository.GetDefaultAsync(cancellationToken);
        if (settings is null)
        {
            // A live record already named "FID2 development" that is not the default makes this insert fail on the name's
            // unique index and stops start: make that record the default, or rename it.
            settings = ConnectionProfile.Create(
                new ConnectionProfileName(ConnectorDevSeedOptions.SettingsName),
                new ClientSap(1),
                new ClientSystemTitle(seed.ClientSystemTitle),
                new SecurityPolicy(SecurityPolicy.Max),
                new TimeoutSeconds(30),
                new MaxPduSize(1024),
                isDefault: true);
            settingsRepository.Insert(settings);
            LogSettingsCreated(logger, ConnectorDevSeedOptions.SettingsName);
        }

        var encryption = new DeviceKey(Convert.FromHexString(seed.EncryptionKeyHex));
        var authentication = new DeviceKey(Convert.FromHexString(seed.AuthenticationKeyHex));
        var master = new DeviceKey(Convert.FromHexString(seed.MasterKeyHex));

        int added = 0;
        for (int index = 0; index < seed.Count; index++)
        {
            string value = seed.NameOf(index);
            var name = new LogicalDeviceName(value);
            if (await profiles.IsTakenAsync(name, cancellationToken))
            {
                continue;
            }

            var device = new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(value));
            // Until the seed opens the simulator's model profiles (FID2, with these keys as defaults), each profile names the
            // connection profile and holds the keys itself, and its title is entered: with no model profile it is Generic.
            var profile = DeviceProfile.Open(device, deviceModelId: null, name);
            profile.UseConnectionProfile(settings.Id);
            profile.EnterSystemTitle(Fid2Standard.Derive(name));
            profile.SetKeys(encryption, authentication, master, model: null);
            profiles.Insert(profile);
            added++;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        string first = seed.NameOf(0);
        string last = seed.NameOf(seed.Count - 1);
        LogSeeded(logger, added, seed.Count, first, last);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Development seed: created the default connection profile \"{Name}\".")]
    private static partial void LogSettingsCreated(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Development seed: added {Added} of {Count} Ready device profiles, {First} to {Last}; the rest already existed.")]
    private static partial void LogSeeded(ILogger logger, int added, int count, string first, string last);
}
