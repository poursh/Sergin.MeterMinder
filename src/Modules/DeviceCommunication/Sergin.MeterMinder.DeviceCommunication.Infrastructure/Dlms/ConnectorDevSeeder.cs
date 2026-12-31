using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Aggregates;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// Development only (<see cref="ConnectorListenerExtensions.AddConnectorListener"/> registers it there, and only with a
/// <see cref="ConnectorDevSeedOptions.Count"/> above zero): before the listener opens, makes sure the live default connection
/// profile exists ("FID2 development", created when no record is the default), that each copied model named in
/// <see cref="ConnectorDevSeedOptions.ModelNames"/> has a live FID2 model profile holding the test keys as its defaults, and
/// that every name of the configured range has a Ready profile. Each profile names the device id
/// <see cref="ConnectorDevSeedOptions.DeviceIdOf"/> derives from its name, the id <c>dev-seed.sql</c> gives the simulator's
/// DeviceManagement devices and their copy rows (<c>dc.device</c>), so the two meet in whichever order they are seeded.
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
/// A device the copy does not know (dev-seed.sql not run, or run before the dc migrations) is opened as before the model
/// profiles: with no model it is Generic, so it holds the keys and the connection profile itself and its FID2-derived title is
/// entered. Idempotent: a model profile already FID2 with defaults, or a profile already inheriting, is left as it is.
/// </para>
/// <para>
/// A gateway (DCU) of <see cref="ConnectorDevSeedOptions.Gateways"/> gets a profile only when the copy knows it, and so does each
/// meter behind it: the Connector must know that the one is a gateway and that the others do not connect themselves. A meter's
/// profile takes the link <c>dev-seed.sql</c> gives its device, unless DeviceManagement has said something about it since, and an
/// address when it has none. An address someone set stays.
/// </para>
/// <para>
/// A Goldcard DCU of <see cref="ConnectorDevSeedOptions.Goldcard"/> and its meters follow the same rule. The model profile of the
/// DCUs is set up once, while it is missing or still as Sync opens it: whatever someone changes or clears there later stays.
/// </para>
/// </remarks>
internal sealed partial class ConnectorDevSeeder(
    IServiceScopeFactory scopes,
    DeviceStandardRegistry standards,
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
        IDeviceCommunicationUnitOfWork unitOfWork = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>();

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

        if (seed.LocalTime.Count > 0)
        {
            await SeedLocalTimeAsync(scope, seed, settings, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        if (seed.Gateways.Count > 0)
        {
            int addressed = await EnsureGatewayAddressesAsync(scope, GatewayMeters(seed), cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            LogGatewaysSeeded(logger, behind, addressed);
        }

        if (seed.Goldcard.Count > 0)
        {
            await SeedGoldcardAsync(scope, unitOfWork, seed, cancellationToken);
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

        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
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
                profile = DeviceModelProfile.Open(modelId, ConnectorDevSeedStandards.Fid2);
                modelProfiles.Insert(profile);
                touched = true;
            }
            else if (profile.Standard == DeviceStandardCode.Generic)
            {
                profile.Update(ConnectorDevSeedStandards.Fid2, profile.ConnectionProfileId);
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
    private async Task<int> EnsureDeviceProfilesAsync(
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
                profile.EnterSystemTitle(standards.Get(ConnectorDevSeedStandards.Fid2).SystemTitleFor(name, entered: null).Value);
                profile.SetKeys(keys.Encryption, keys.Authentication, keys.Master, model);
            }

            profiles.Insert(profile);
            added++;
        }

        return added;
    }

    /// <summary>The meters behind the seed's FID2 gateways.</summary>
    private static IEnumerable<GatewayMeter> GatewayMeters(ConnectorDevSeedOptions seed) =>
        Enumerable.Range(0, seed.Gateways.Count).SelectMany(index => seed.Gateways.MeterSerialsOf(index).Select(serial =>
            new GatewayMeter(seed.Gateways.NameOf(index), seed.NameOf(serial), ConnectorDevSeedGatewayOptions.AddressOf(serial))));

    /// <summary>
    /// Puts each of the meters under its gateway and gives it an address there when it has none. Returns how many addresses it set.
    /// </summary>
    private static async Task<int> EnsureGatewayAddressesAsync(
        IServiceScope scope, IEnumerable<GatewayMeter> meters, CancellationToken cancellationToken)
    {
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        GatewayMeter[] all = [.. meters];
        IReadOnlyDictionary<DeviceReference, Device> copied = await scope.ServiceProvider.GetRequiredService<IDeviceRepository>().GetDevicesAsync(
            [.. all.SelectMany(meter => new[] { meter.Gateway, meter.Name }).Distinct().Select(DeviceOf)], cancellationToken);
        var network = new GatewayNetworkId(0);

        int addressed = 0;
        foreach (GatewayMeter seeded in all)
        {
            DeviceReference gateway = DeviceOf(seeded.Gateway);
            DeviceReference device = DeviceOf(seeded.Name);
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

            var address = new GatewayPhysicalAddress(seeded.Address);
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

    private async Task SeedGoldcardAsync(
        IServiceScope scope, IDeviceCommunicationUnitOfWork unitOfWork, ConnectorDevSeedOptions seed, CancellationToken cancellationToken)
    {
        GatewayMeter[] meters =
        [
            .. Enumerable.Range(0, seed.Goldcard.Count).SelectMany(index => seed.Goldcard.MeterNumbersOf(index).Select(number =>
                new GatewayMeter(seed.Goldcard.NameOf(index), number, Encoding.ASCII.GetBytes(number)))),
        ];

        await EnsureGoldcardModelProfilesAsync(scope, seed, cancellationToken);
        int added = await EnsureGoldcardDeviceProfilesAsync(
            scope,
            [.. Enumerable.Range(0, seed.Goldcard.Count).Select(seed.Goldcard.NameOf), .. meters.Select(meter => meter.Name)],
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        int addressed = await EnsureGatewayAddressesAsync(scope, meters, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        LogGoldcardSeeded(logger, added, addressed);
    }

    /// <summary>
    /// Gives the copied DCU model the Goldcard standard, its connection profile and the password, only while its profile is missing
    /// or nobody has touched it. A meter model without a profile gets a Generic one.
    /// </summary>
    private static async Task EnsureGoldcardModelProfilesAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, CancellationToken cancellationToken)
    {
        IDeviceCommunicationDbContext context = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>();
        IDeviceModelProfileRepository modelProfiles = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        string dcuModel = seed.Goldcard.DcuModelName;
        string meterModel = seed.Goldcard.MeterModelName;

        List<DeviceModel> models = await context.Set<DeviceModel>().AsNoTracking()
            .Where(m => m.RemovedAtUtc == null
                && (m.Name == dcuModel && m.Kind == DeviceKind.Gateway || m.Name == meterModel && m.Kind == DeviceKind.Meter))
            .ToListAsync(cancellationToken);

        foreach (DeviceModel model in models)
        {
            DeviceModelProfile? profile = await modelProfiles.GetByModelAsync(model.DeviceModelId, cancellationToken);
            bool untouched = profile is null || IsUntouched(context, profile);
            if (profile is null)
            {
                profile = DeviceModelProfile.Open(model.DeviceModelId);
                modelProfiles.Insert(profile);
            }

            if (untouched && model.Kind == DeviceKind.Gateway)
            {
                ConnectionProfile connection = await EnsureGoldcardConnectionProfileAsync(scope, seed, cancellationToken);
                profile.Update(ConnectorDevSeedStandards.GoldcardDcu, connection.Id);
                profile.SetDefaultPassword(new DevicePassword(seed.Goldcard.Password));
            }
        }
    }

    /// <summary>
    /// Whether the model profile is as Sync or the added event opened it. Both only insert, so a modified time means that someone
    /// edited it, even when they put every value back. A firmware override alone does not stamp the row, so the values count too.
    /// </summary>
    private static bool IsUntouched(IDeviceCommunicationDbContext context, DeviceModelProfile profile)
        => context.Set<DeviceModelProfile>().Entry(profile).Property<DateTime?>(AuditColumns.ModifiedAtUtc).CurrentValue is null
            && profile.Standard == DeviceStandardCode.Generic
            && profile is { ConnectionProfileId: null, Password: null, FirmwareConnections.Count: 0 }
            && keyKinds.All(kind => profile.DefaultKey(kind) is null);

    /// <summary>
    /// Creates the connection profile with the time zone and gives it to its meters, but for one that has another of its own. Once:
    /// while a live record has the name, nothing is touched.
    /// </summary>
    private static async Task SeedLocalTimeAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, ConnectionProfile settings, CancellationToken cancellationToken)
    {
        DbSet<ConnectionProfile> stored = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<ConnectionProfile>();
        var name = new ConnectionProfileName(seed.LocalTime.ConnectionProfileName);
        if (await stored.AnyAsync(c => c.Name == name, cancellationToken))
        {
            return;
        }

        var connection = ConnectionProfile.Create(
            name,
            settings.ClientSap,
            settings.ClientSystemTitle,
            settings.SecurityPolicy,
            settings.ResponseTimeout,
            settings.MaxPduSize,
            isDefault: false,
            settings.MaxParallelAssociations,
            ClockTimeZone.From(seed.LocalTime.TimeZone));
        stored.Add(connection);

        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        for (int index = 0; index < seed.LocalTime.Count; index++)
        {
            var device = new DeviceReference(ConnectorDevSeedOptions.DeviceIdOf(seed.NameOf(seed.LocalTime.FirstSerial + (uint)index)));
            if (await profiles.GetByDeviceAsync(device, cancellationToken) is { } profile
                && (profile.ConnectionProfileId is null || profile.ConnectionProfileId == settings.Id))
            {
                profile.UseConnectionProfile(connection.Id);
            }
        }
    }

    /// <summary>The live connection profile of that name, whatever it holds, else a new one.</summary>
    private static async Task<ConnectionProfile> EnsureGoldcardConnectionProfileAsync(
        IServiceScope scope, ConnectorDevSeedOptions seed, CancellationToken cancellationToken)
    {
        DbSet<ConnectionProfile> stored = scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>().Set<ConnectionProfile>();
        var name = new ConnectionProfileName(ConnectorDevSeedGoldcardOptions.ConnectionProfileName);

        ConnectionProfile? connection = stored.Local.SingleOrDefault(c => c.Name == name)
            ?? await stored.SingleOrDefaultAsync(c => c.Name == name, cancellationToken);
        if (connection is not null)
        {
            return connection;
        }

        connection = ConnectionProfile.Create(
            name,
            new ClientSap(1),
            new ClientSystemTitle(seed.ClientSystemTitle),
            new SecurityPolicy(0),
            new TimeoutSeconds(30),
            new MaxPduSize(1024),
            isDefault: false,
            new MaxParallelAssociations(MaxParallelAssociations.Min));
        stored.Add(connection);

        return connection;
    }

    /// <summary>
    /// Opens the profile of each device the copy knows, and names one that Sync opened: neither standard reads a name from the
    /// device id. Returns how many it opened.
    /// </summary>
    private static async Task<int> EnsureGoldcardDeviceProfilesAsync(
        IServiceScope scope, IReadOnlyCollection<string> names, CancellationToken cancellationToken)
    {
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        IReadOnlyDictionary<DeviceReference, Device> copied = await scope.ServiceProvider.GetRequiredService<IDeviceRepository>()
            .GetDevicesAsync([.. names.Select(DeviceOf)], cancellationToken);

        int added = 0;
        foreach (string value in names)
        {
            var name = new LogicalDeviceName(value);
            if (!copied.TryGetValue(DeviceOf(value), out Device? row))
            {
                continue;
            }

            DeviceProfile? profile = await profiles.GetByDeviceAsync(row.DeviceId, cancellationToken);
            if (profile is { LogicalDeviceName: not null } || await profiles.IsTakenAsync(name, cancellationToken))
            {
                continue;
            }

            if (profile is null)
            {
                profiles.Insert(DeviceProfile.Open(row.DeviceId, row.DeviceModelId, name));
                added++;
            }
            else
            {
                profile.Rename(name);
            }
        }

        return added;
    }

    private static DeviceReference DeviceOf(string name) => new(ConnectorDevSeedOptions.DeviceIdOf(name));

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

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Development seed: added {Added} profiles of Goldcard DCUs and their meters, and set {Addressed} addresses. A DCU that is "
            + "not in DeviceManagement's copy yet is left out: run dev-seed.sql, then restart the Connector.")]
    private static partial void LogGoldcardSeeded(ILogger logger, int added, int addressed);

    private static DeviceKey? OwnKeyOf(DeviceProfile profile, DeviceKeyKind kind) => kind switch
    {
        DeviceKeyKind.Encryption => profile.EncryptionKey,
        DeviceKeyKind.Authentication => profile.AuthenticationKey,
        DeviceKeyKind.Master => profile.MasterKey,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    /// <summary>A seeded meter behind a gateway: both names, and the address the simulated gateway knows it by.</summary>
    private sealed record GatewayMeter(string Gateway, string Name, byte[] Address);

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
