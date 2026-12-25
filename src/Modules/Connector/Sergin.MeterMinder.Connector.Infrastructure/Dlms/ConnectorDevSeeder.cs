using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.Devices;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.Connector.Infrastructure.Data;

namespace Sergin.MeterMinder.Connector.Infrastructure.Dlms;

/// <summary>
/// Development only (<see cref="ConnectorListenerExtensions.AddConnectorListener"/> registers it there, and only with a
/// <see cref="ConnectorDevSeedOptions.Count"/> above zero): before the listener opens, makes sure the live default connection
/// profile exists ("FID2 development", created when no record is the default), that each copied model named in
/// <see cref="ConnectorDevSeedOptions.ModelNames"/> has a live FID2 model profile holding the test keys as its defaults, and
/// that every name of the configured range has a Ready profile. Each profile names the device id
/// <see cref="ConnectorDevSeedOptions.DeviceIdOf"/> derives from its name, the id <c>dev-seed.sql</c> gives the simulator's
/// DeviceManagement devices and their copy rows (<c>cn.device</c>), so the two meet in whichever order they are seeded.
/// </summary>
/// <remarks>
/// <para>
/// A device the copy knows is opened on its model. While that model profile's defaults are the test keys, the device holds no
/// key or connection profile of its own: it inherits the keys, takes the default connection profile, and readiness derives its
/// title from its name under FID2. A profile seeded before the model profiles (own keys equal to those defaults, no model) is
/// attached to its model and each own key equal to the test key is cleared; the effective keys stay the same, so its push
/// counter stays. An own key that differs (one someone set since) is kept.
/// </para>
/// <para>
/// A device the copy does not know (dev-seed.sql not run, or run before the cn migrations) is opened as before the model
/// profiles: with no model it is Generic, so it holds the keys and the connection profile itself and its FID2-derived title is
/// entered. Idempotent: a model profile already FID2 with defaults, or a profile already inheriting, is left as it is.
/// </para>
/// <para>
/// A gateway (DCU) of <see cref="ConnectorDevSeedOptions.Gateways"/> gets a profile only when the copy knows it, and so does each
/// meter behind it: the Connector must know that the one is a gateway and that the others do not connect themselves. A meter's
/// profile takes the link <c>dev-seed.sql</c> gives its device, unless DeviceManagement has said something about it since, and an
/// address when it has none. An address someone set stays.
/// </para>
/// </remarks>
internal sealed partial class ConnectorDevSeeder(
    IServiceScopeFactory scopes,
    IOptions<ConnectorDevSeedOptions> options,
    ILogger<ConnectorDevSeeder> logger) : IHostedService
{
    private static readonly DeviceKeyKind[] keyKinds = [DeviceKeyKind.Encryption, DeviceKeyKind.Authentication, DeviceKeyKind.Master];

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ConnectorDevSeedOptions seed = options.Value;
        if (seed.Count <= 0)
        {
            return;
        }

        using IServiceScope scope = scopes.CreateScope();
        IConnectorUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>();

        ConnectionProfile settings = await EnsureDefaultConnectionProfileAsync(scope, seed, cancellationToken);

        var keys = new SeedKeys(
            new DeviceKey(Convert.FromHexString(seed.EncryptionKeyHex)),
            new DeviceKey(Convert.FromHexString(seed.AuthenticationKeyHex)),
            new DeviceKey(Convert.FromHexString(seed.MasterKeyHex)));

        int models = await EnsureModelProfilesAsync(scope, seed, keys, cancellationToken);

        // Saved first: the model profiles' new defaults reach their devices (a fan-out in this save) while an earlier seeded
        // device still holds the same keys itself, so its push counter stays; the next save then drops its own keys equal to them, which
        // changes no effective key.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        int added = await EnsureDeviceProfilesAsync(
            scope, [.. Enumerable.Range(0, seed.Count).Select(seed.NameOf)], openUnknown: true, settings, keys, cancellationToken);
        int behind = await EnsureDeviceProfilesAsync(
            scope, GatewayNames(seed), openUnknown: false, settings, keys, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (seed.Gateways.Count > 0)
        {
            int addressed = await EnsureGatewayAddressesAsync(scope, seed, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            LogGatewaysSeeded(logger, behind, addressed);
        }

        string first = seed.NameOf(0);
        string last = seed.NameOf(seed.Count - 1);
        LogSeeded(logger, models, added, seed.Count, first, last);
    }

    private async Task<ConnectionProfile> EnsureDefaultConnectionProfileAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, CancellationToken cancellationToken)
    {
        IConnectionProfileRepository settingsRepository = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();

        ConnectionProfile? settings = await settingsRepository.GetDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        // A live record already named "FID2 development" that is not the default makes this insert fail on the name's
        // unique index and stops start: make that record the default, or rename it.
        settings = ConnectionProfile.Create(
            new ConnectionProfileName(ConnectorDevSeedOptions.SettingsName),
            new ClientSap(1),
            new ClientSystemTitle(seed.ClientSystemTitle),
            new SecurityPolicy(SecurityPolicy.Max),
            new TimeoutSeconds(30),
            new MaxPduSize(1024),
            isDefault: true,
            new MaxParallelAssociations(MaxParallelAssociations.Min));
        settingsRepository.Insert(settings);
        LogSettingsCreated(logger, ConnectorDevSeedOptions.SettingsName);

        return settings;
    }

    /// <summary>
    /// For each live copied model with one of the configured names: opens its model profile when it has none, makes a Generic
    /// one FID2, and gives one holding no default key the test keys. Returns how many model profiles it opened or changed.
    /// </summary>
    private static async Task<int> EnsureModelProfilesAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, SeedKeys keys, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<string> names = seed.ModelNamesOrDefault;
        if (names.Count == 0)
        {
            return 0;
        }

        IConnectorDbContext context = scope.ServiceProvider.GetRequiredService<IConnectorDbContext>();
        IDeviceModelProfileRepository modelProfiles = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();

        List<DeviceModelReference> modelIds = await context.Set<DeviceModel>()
            .Where(m => m.RemovedAtUtc == null && names.Contains(m.Name))
            .Select(m => m.DeviceModelId)
            .ToListAsync(cancellationToken);

        int changed = 0;
        foreach (DeviceModelReference modelId in modelIds)
        {
            DeviceModelProfile? profile = await modelProfiles.GetByModelAsync(modelId, cancellationToken);
            bool touched = false;
            if (profile is null)
            {
                profile = DeviceModelProfile.Open(modelId, DeviceStandardCode.Fid2);
                modelProfiles.Insert(profile);
                touched = true;
            }
            else if (profile.Standard == DeviceStandardCode.Generic)
            {
                profile.Update(DeviceStandardCode.Fid2, profile.ConnectionProfileId);
                touched = true;
            }

            if (keyKinds.All(kind => profile.DefaultKey(kind) is null))
            {
                profile.SetDefaultKeys(keys.Encryption, keys.Authentication, keys.Master);
                touched = true;
            }

            changed += touched ? 1 : 0;
        }

        return changed;
    }

    /// <summary>The names of the seed's gateways and of the meters behind them.</summary>
    private static IReadOnlyCollection<string> GatewayNames(ConnectorDevSeedOptions seed) =>
    [
        .. Enumerable.Range(0, Math.Max(seed.Gateways.Count, 0)).SelectMany(index =>
            seed.Gateways.MeterSerialsOf(index).Select(seed.NameOf).Prepend(seed.Gateways.NameOf(index))),
    ];

    /// <summary>
    /// Opens the profile of each name that has none, and moves an earlier seeded one onto its model's keys. A device the copy does
    /// not know gets a profile only with <paramref name="openUnknown"/>. Returns how many it opened.
    /// </summary>
    private static async Task<int> EnsureDeviceProfilesAsync(
        IServiceScope scope,
        IReadOnlyCollection<string> names,
        bool openUnknown,
        ConnectionProfile settings,
        SeedKeys keys,
        CancellationToken cancellationToken)
    {
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        IDeviceModelProfileRepository modelProfiles = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        IDeviceRepository copy = scope.ServiceProvider.GetRequiredService<IDeviceRepository>();

        IReadOnlyDictionary<DeviceReference, Device> copied = await copy.GetDevicesAsync(
            [.. names.Select(name => new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(name)))], cancellationToken);

        int added = 0;
        foreach (string value in names)
        {
            var name = new LogicalDeviceName(value);
            var device = new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(value));
            DeviceModelReference? modelId = copied.TryGetValue(device, out Device? row) ? row.DeviceModelId : null;
            DeviceModelProfile? model = modelId is null ? null : await modelProfiles.GetByModelAsync(modelId, cancellationToken);
            bool inherits = model is not null && keys.AreTheDefaultsOf(model);

            DeviceProfile? profile = await profiles.GetByDeviceAsync(device, cancellationToken);
            if (profile is not null)
            {
                // Seeded before the model profiles: onto its model, and its own keys (the same as the defaults) dropped.
                if (modelId is not null && profile.DeviceModelId is null)
                {
                    profile.AttachToModel(modelId);
                }

                // Only a key that is the test key itself: the model's default is the same, so no effective key and no
                // counter changes. A key someone set since is theirs and stays.
                if (inherits && profile.DeviceModelId == modelId)
                {
                    foreach (DeviceKeyKind kind in keyKinds.Where(kind => OwnKeyOf(profile, kind) is { } own && own == keys.Of(kind)))
                    {
                        profile.ClearKey(kind, model);
                    }
                }

                continue;
            }

            if (row is null && !openUnknown || await profiles.IsTakenAsync(name, cancellationToken))
            {
                // Unknown, or another device's profile holds the name: left alone.
                continue;
            }

            profile = DeviceProfile.Open(device, modelId, name);
            if (!inherits)
            {
                // No FID2 model profile with the test keys: the device holds them and the connection profile itself, and its
                // title is entered (under Generic it is not derived).
                profile.UseConnectionProfile(settings.Id);
                profile.EnterSystemTitle(Fid2Standard.Derive(name));
                profile.SetKeys(keys.Encryption, keys.Authentication, keys.Master, model);
            }

            profiles.Insert(profile);
            added++;
        }

        return added;
    }

    /// <summary>
    /// Puts each meter of the seed's gateways under its gateway and gives it an address there when it has none. Returns how many
    /// addresses it set.
    /// </summary>
    private static async Task<int> EnsureGatewayAddressesAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, CancellationToken cancellationToken)
    {
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        IReadOnlyDictionary<DeviceReference, Device> copied = await scope.ServiceProvider.GetRequiredService<IDeviceRepository>().GetDevicesAsync(
            [.. GatewayNames(seed).Select(name => new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(name)))], cancellationToken);
        var network = new GatewayNetworkId(0);

        int addressed = 0;
        foreach ((int index, uint serial) in Enumerable.Range(0, seed.Gateways.Count)
            .SelectMany(index => seed.Gateways.MeterSerialsOf(index).Select(serial => (index, serial))))
        {
            var gateway = new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(seed.Gateways.NameOf(index)));
            var device = new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(seed.NameOf(serial)));
            if (!copied.ContainsKey(gateway)
                || !copied.TryGetValue(device, out Device? row)
                || await profiles.GetByDeviceAsync(device, cancellationToken) is not { } meter)
            {
                continue;
            }

            // The time of the copy's row, so every later event is newer. A time already there is DeviceManagement's own word.
            if (meter.GatewaySourceAtUtc is null)
            {
                meter.ApplyGateway(gateway, row.SourceOccurredAtUtc);
            }

            var address = new GatewayPhysicalAddress(ConnectorDevSeedGatewayOptions.AddressOf(serial));
            if (meter.GatewayDeviceId == gateway
                && meter.GatewayPhysicalAddress is null
                && !await profiles.IsGatewayAddressTakenByOtherAsync(gateway, network, address, meter.Id, cancellationToken))
            {
                meter.SetGatewayAddress(network, address);
                addressed++;
            }
        }

        return addressed;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Development seed: created the default connection profile \"{Name}\".")]
    private static partial void LogSettingsCreated(ILogger logger, string name);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Development seed: opened or updated {Models} FID2 device model profiles; added {Added} of {Count} device profiles, {First} to {Last}; the rest already existed.")]
    private static partial void LogSeeded(ILogger logger, int models, int added, int count, string first, string last);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Development seed: added {Added} profiles of gateways and their meters, and set {Addressed} addresses. A gateway that is not "
            + "in DeviceManagement's copy yet is left out: run dev-seed.sql, then restart the Connector.")]
    private static partial void LogGatewaysSeeded(ILogger logger, int added, int addressed);

    private static DeviceKey? OwnKeyOf(DeviceProfile profile, DeviceKeyKind kind) => kind switch
    {
        DeviceKeyKind.Encryption => profile.EncryptionKey,
        DeviceKeyKind.Authentication => profile.AuthenticationKey,
        DeviceKeyKind.Master => profile.MasterKey,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>The three test keys of the seed.</summary>
    private sealed record SeedKeys(DeviceKey Encryption, DeviceKey Authentication, DeviceKey Master)
    {
        public DeviceKey Of(DeviceKeyKind kind) => kind switch
        {
            DeviceKeyKind.Encryption => Encryption,
            DeviceKeyKind.Authentication => Authentication,
            DeviceKeyKind.Master => Master,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

        /// <summary>Whether <paramref name="model"/>'s defaults are exactly these keys, so a device on it inherits them.</summary>
        public bool AreTheDefaultsOf(DeviceModelProfile model)
            => model.EncryptionKey == Encryption && model.AuthenticationKey == Authentication && model.MasterKey == Master;
    }
}
