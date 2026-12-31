using System.Security.Cryptography;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A FID2 profile left Pending <c>SystemTitleInUse</c> is judged again in the save in which the title's holder lets go of it
/// (enters or derives another title, or is retired), so it does not wait for a change of its own; the title holders are
/// asked for once per batch of profiles judged together; and a model switched to a standard that derives titles names its
/// unnamed devices from their device id text, as a new device on it would be named.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileTitleReleaseTests(SerginWebApiFactory<Program> factory)
{
    private readonly DeviceModelProfileCommandTests models = new(factory);
    private readonly DeviceProfileCommandTests devices = new(factory);
    private readonly DeviceManagementCopyTests copy = new(factory);

    [Fact]
    public async Task HolderEntersAnotherTitle_TheProfileWaitingForItBecomesReady()
    {
        (Guid holder, Guid waiting, LogicalDeviceName name) = await HeldTitleAsync();

        await ChangeAsync(holder, profile => profile.EnterSystemTitle(RandomTitle()));

        DeviceProfile ready = await devices.LoadAsync(waiting);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Null(ready.PendingReason);
        Assert.Equal(Fid2Standard.Derive(name), ready.SystemTitle);
    }

    // The holder's model switched to FID2: the fan-out gives the holder no title (its name is no FID2 name), and the
    // profile waiting for the title it held is judged again in the same save.
    [Fact]
    public async Task HoldersModelSwitchedToFid2_TheProfileWaitingForItsTitleBecomesReady()
    {
        (Guid holder, Guid waiting, LogicalDeviceName name) = await HeldTitleAsync();
        DeviceModelReference holderModel = (await devices.LoadAsync(holder)).DeviceModelId!;
        DeviceModelProfileId modelProfile = await ModelProfileIdAsync(holderModel);

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent = await SendModelUpdateAsync(
            factory, new UpdateDeviceModelProfileCommand(modelProfile, Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Null((await devices.LoadAsync(holder)).SystemTitle);
        DeviceProfile ready = await devices.LoadAsync(waiting);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Equal(Fid2Standard.Derive(name), ready.SystemTitle);
    }

    [Fact]
    public async Task HolderRetired_TheProfileWaitingForItBecomesReady()
    {
        (Guid holder, Guid waiting, LogicalDeviceName name) = await HeldTitleAsync();
        DeviceReference device = (await devices.LoadAsync(holder)).DeviceId;

        await copy.DeliverAsync("dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow, device.Value));

        DeviceProfile ready = await devices.LoadAsync(waiting);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Equal(Fid2Standard.Derive(name), ready.SystemTitle);
    }

    // The waiting profile is the older row here, so the save writes it before the holder's retirement unless the order is
    // settled: the title's unique index is over live rows, and the holder is live until its own update.
    [Fact]
    public async Task HolderRetired_AWaitingProfileOlderThanTheHolder_BecomesReady()
    {
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        (_, Guid fid2) = await models.OpenModelAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid waiting = await OpenDeviceAsync(fid2, name: null, title: null);
        (_, Guid generic) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        Guid holder = await OpenDeviceAsync(generic, new LogicalDeviceName($"gen-{RandomNumberGenerator.GetHexString(8)}"), Fid2Standard.Derive(name));
        await ChangeAsync(waiting, profile => profile.Rename(name));
        Assert.Equal(DeviceProfilePendingReason.SystemTitleInUse, (await devices.LoadAsync(waiting)).PendingReason);
        DeviceReference device = (await devices.LoadAsync(holder)).DeviceId;

        await copy.DeliverAsync("dm.device.deleted.v1", new DeviceDeletedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow, device.Value));

        DeviceProfile ready = await devices.LoadAsync(waiting);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Equal(Fid2Standard.Derive(name), ready.SystemTitle);
    }

    [Fact]
    public async Task HolderEntersAnotherTitle_AWaitingProfileOlderThanTheHolder_BecomesReady()
    {
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        (_, Guid fid2) = await models.OpenModelAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid waiting = await OpenDeviceAsync(fid2, name: null, title: null);
        (_, Guid generic) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        Guid holder = await OpenDeviceAsync(generic, new LogicalDeviceName($"gen-{RandomNumberGenerator.GetHexString(8)}"), Fid2Standard.Derive(name));
        await ChangeAsync(waiting, profile => profile.Rename(name));
        Assert.Equal(DeviceProfilePendingReason.SystemTitleInUse, (await devices.LoadAsync(waiting)).PendingReason);

        await ChangeAsync(holder, profile => profile.EnterSystemTitle(RandomTitle()));

        Assert.Equal(DeviceProfileStatus.Ready, (await devices.LoadAsync(waiting)).Status);
    }

    // I4: judging a model's devices again asks for the holders of the titles they derive in one lookup, not one per device.
    [Fact]
    public async Task FanOut_AsksForTitleHoldersOnce()
    {
        (Guid profile, Guid model) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());

        for (int i = 0; i < 4; i++)
        {
            await OpenDeviceAsync(model, new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), RandomTitle());
        }

        var counter = new TitleLookups();
        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            Type inner = services.Last(d => d.ServiceType == typeof(IDeviceProfileRepository)).ImplementationType!;
            services.AddTransient<IDeviceProfileRepository>(provider => new CountingProfileRepository(
                (IDeviceProfileRepository)ActivatorUtilities.CreateInstance(provider, inner), counter));
        }));

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent = await SendModelUpdateAsync(
            host, new UpdateDeviceModelProfileCommand(new DeviceModelProfileId(profile), Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Equal(0, counter.Single);
        Assert.Equal(1, counter.Batched);
        foreach (DeviceProfile device in await DevicesOnAsync(model))
        {
            Assert.Equal(DeviceProfileStatus.Ready, device.Status);
        }
    }

    // I5: a model switched to FID2 names its unnamed devices from their device id text when the text is a free FID2 name;
    // a set name is never rewritten, a text that is no FID2 name and a name held elsewhere fill nothing.
    [Fact]
    public async Task ModelSwitchedToFid2_FillsUnnamedDevicesFromTheirDeviceIdText()
    {
        (Guid profile, Guid model) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        string fid2Text = DeviceProfileCommandTests.UniqueFid2Name();
        string takenText = DeviceProfileCommandTests.UniqueFid2Name();
        Guid fillable = await DeliverCreatedAsync(model, fid2Text);
        Guid notFid2 = await DeliverCreatedAsync(model, $"meter-{RandomNumberGenerator.GetHexString(8)}");
        Guid taken = await DeliverCreatedAsync(model, takenText);
        (_, Guid elsewhere) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        await OpenDeviceAsync(elsewhere, new LogicalDeviceName(takenText), RandomTitle());
        var keptName = new LogicalDeviceName($"gen-{RandomNumberGenerator.GetHexString(8)}");
        Guid named = await DeliverCreatedAsync(model, DeviceProfileCommandTests.UniqueFid2Name());
        await ChangeAsync(named, p => p.Rename(keptName));
        Assert.Null((await devices.LoadAsync(fillable)).LogicalDeviceName);

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent = await SendModelUpdateAsync(
            factory, new UpdateDeviceModelProfileCommand(new DeviceModelProfileId(profile), Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile filled = await devices.LoadAsync(fillable);
        Assert.Equal(new LogicalDeviceName(fid2Text), filled.LogicalDeviceName);
        Assert.Equal(Fid2Standard.Derive(new LogicalDeviceName(fid2Text)), filled.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Ready, filled.Status);
        Assert.Null((await devices.LoadAsync(notFid2)).LogicalDeviceName);
        Assert.Null((await devices.LoadAsync(taken)).LogicalDeviceName);
        DeviceProfile kept = await devices.LoadAsync(named);
        Assert.Equal(keptName, kept.LogicalDeviceName);
        Assert.Equal(DeviceProfilePendingReason.NameInvalidForStandard, kept.PendingReason);
    }

    // I5 for Sync: a live profile with no name on a FID2 model (its name was held elsewhere when it opened) is named from
    // its device id text by the next Sync, once the name is free.
    [Fact]
    public async Task Sync_FillsAnUnnamedProfileOnAFid2Model()
    {
        (_, Guid model) = await models.OpenModelAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        string text = DeviceProfileCommandTests.UniqueFid2Name();
        Guid profile = await OpenDeviceAsync(model, name: null, title: null);
        await WriteCopyAsync((await devices.LoadAsync(profile)).DeviceId, text, model);
        Assert.Equal(DeviceProfilePendingReason.NoName, (await devices.LoadAsync(profile)).PendingReason);

        using IServiceScope scope = factory.Services.CreateScope();
        await DeviceCommunicationSync.RunSucceededAsync(factory.Services, scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());

        DeviceProfile filled = await devices.LoadAsync(profile);
        Assert.Equal(new LogicalDeviceName(text), filled.LogicalDeviceName);
        Assert.Equal(DeviceProfileStatus.Ready, filled.Status);
    }

    /// <summary>
    /// A Generic holder that entered the title a FID2 name derives, and a FID2 profile with that name, Pending
    /// <c>SystemTitleInUse</c>; both with every key.
    /// </summary>
    private async Task<(Guid Holder, Guid Waiting, LogicalDeviceName Name)> HeldTitleAsync()
    {
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        (_, Guid generic) = await models.OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        Guid holder = await OpenDeviceAsync(generic, new LogicalDeviceName($"gen-{RandomNumberGenerator.GetHexString(8)}"), Fid2Standard.Derive(name));
        (_, Guid fid2) = await models.OpenModelAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid waiting = await OpenDeviceAsync(fid2, name, title: null);

        DeviceProfile pending = await devices.LoadAsync(waiting);
        Assert.Equal(DeviceProfilePendingReason.SystemTitleInUse, pending.PendingReason);
        Assert.Null(pending.SystemTitle);

        return (holder, waiting, name);
    }

    private async Task<Guid> OpenDeviceAsync(Guid model, LogicalDeviceName? name, SystemTitle? title)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), new DeviceModelReference(model), name);

        if (title is not null)
        {
            profile.EnterSystemTitle(title);
        }

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    private async Task ChangeAsync(Guid profile, Action<DeviceProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile loaded = (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile)))!;
        change(loaded);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    // The device's created event, as DeviceManagement raises it: it copies the id text and opens the profile on the model.
    private async Task<Guid> DeliverCreatedAsync(Guid model, string deviceIdText)
    {
        var device = Guid.CreateVersion7();
        await copy.DeliverAsync(
            "dm.device.created.v1", new DeviceCreatedIntegrationEvent(Guid.CreateVersion7(), DateTime.UtcNow, device, deviceIdText, model));

        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile opened = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(device))
            ?? throw new InvalidOperationException($"Device {device} has no live profile.");

        return opened.Id.Value;
    }

    private async Task WriteCopyAsync(DeviceReference device, string text, Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IDeviceRepository>().Insert(Device.Record(device, text, new DeviceModelReference(model), DateTime.UtcNow));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task<DeviceModelProfileId> ModelProfileIdAsync(DeviceModelReference model)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(model))!.Id;
    }

    private async Task<IReadOnlyCollection<DeviceProfile>> DevicesOnAsync(Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByModelAsync(new DeviceModelReference(model));
    }

    private static async Task<ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>>> SendModelUpdateAsync(
        WebApplicationFactory<Program> host, UpdateDeviceModelProfileCommand command)
    {
        using IServiceScope scope = host.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(command.Id));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return await dispatcher.SendVersionedAsync(command, loaded.Value.Version);
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static SystemTitle RandomTitle() => new(RandomNumberGenerator.GetBytes(SystemTitle.Length));

    private sealed class TitleLookups
    {
        private int single;
        private int batched;

        public int Single => Volatile.Read(ref single);

        public int Batched => Volatile.Read(ref batched);

        public void CountSingle() => Interlocked.Increment(ref single);

        public void CountBatched() => Interlocked.Increment(ref batched);
    }

    /// <summary>Counts the title lookups the reassessment makes, then answers as the real repository.</summary>
    private sealed class CountingProfileRepository(IDeviceProfileRepository inner, TitleLookups counter) : IDeviceProfileRepository
    {
        public Task<IReadOnlyCollection<SystemTitleHolder>> SystemTitleHoldersAsync(
            IReadOnlyCollection<SystemTitle> titles, CancellationToken cancellationToken = default)
        {
            counter.CountBatched();
            return inner.SystemTitleHoldersAsync(titles, cancellationToken);
        }

        public Task<bool> IsGatewayAddressTakenByOtherAsync(
            DeviceReference gatewayDeviceId, GatewayNetworkId networkId, GatewayPhysicalAddress address, DeviceProfileId exceptId,
            CancellationToken cancellationToken = default)
            => inner.IsGatewayAddressTakenByOtherAsync(gatewayDeviceId, networkId, address, exceptId, cancellationToken);

        public Task<bool> IsSystemTitleTakenByOtherAsync(SystemTitle title, DeviceProfileId exceptId, CancellationToken cancellationToken = default)
        {
            counter.CountSingle();
            return inner.IsSystemTitleTakenByOtherAsync(title, exceptId, cancellationToken);
        }

        public Task<IReadOnlyCollection<DeviceProfile>> GetWaitingForSystemTitleAsync(CancellationToken cancellationToken = default)
            => inner.GetWaitingForSystemTitleAsync(cancellationToken);

        public SystemTitle? StoredSystemTitleOf(DeviceProfile profile) => inner.StoredSystemTitleOf(profile);

        public Task<IReadOnlySet<LogicalDeviceName>> NamesTakenAsync(
            IReadOnlyCollection<LogicalDeviceName> names, CancellationToken cancellationToken = default)
            => inner.NamesTakenAsync(names, cancellationToken);

        public Task<IReadOnlyCollection<DeviceProfile>> GetLiveWithoutModelAsync(CancellationToken cancellationToken = default)
            => inner.GetLiveWithoutModelAsync(cancellationToken);

        public Task<IReadOnlyCollection<DeviceProfile>> GetLiveAsync(CancellationToken cancellationToken = default) => inner.GetLiveAsync(cancellationToken);

        public Task<DeviceProfile?> GetByDeviceAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
            => inner.GetByDeviceAsync(deviceId, cancellationToken);

        public Task<bool> AnyUsingSettingsAsync(ConnectionProfileId settingsId, CancellationToken cancellationToken = default)
            => inner.AnyUsingSettingsAsync(settingsId, cancellationToken);

        public Task<bool> AnyInheritingTheDefaultConnectionProfileAsync(CancellationToken cancellationToken = default)
            => inner.AnyInheritingTheDefaultConnectionProfileAsync(cancellationToken);

        public Task<bool> IsRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
            => inner.IsRetiredAsync(deviceId, cancellationToken);

        public Task MarkRetiredAsync(DeviceReference deviceId, CancellationToken cancellationToken = default)
            => inner.MarkRetiredAsync(deviceId, cancellationToken);

        public Task<IReadOnlySet<DeviceReference>> WithProfileOrRetiredAsync(
            IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default)
            => inner.WithProfileOrRetiredAsync(deviceIds, cancellationToken);

        public Task<IReadOnlyCollection<DeviceProfile>> GetByModelAsync(DeviceModelReference modelId, CancellationToken cancellationToken = default)
            => inner.GetByModelAsync(modelId, cancellationToken);

        public Task<IReadOnlyCollection<DeviceProfile>> GetByGatewaysAsync(
            IReadOnlyCollection<DeviceReference> gatewayDeviceIds, CancellationToken cancellationToken = default)
            => inner.GetByGatewaysAsync(gatewayDeviceIds, cancellationToken);

        public Task<IReadOnlyDictionary<DeviceReference, DeviceModelReference>> GetModelsOfAsync(
            IReadOnlyCollection<DeviceReference> deviceIds, CancellationToken cancellationToken = default)
            => inner.GetModelsOfAsync(deviceIds, cancellationToken);

        public Task<bool> IsTakenByOtherAsync(LogicalDeviceName key, DeviceProfileId exceptId, CancellationToken cancellationToken = default)
            => inner.IsTakenByOtherAsync(key, exceptId, cancellationToken);

        public ValueTask<DeviceProfile?> GetAsync(DeviceProfileId id, CancellationToken cancellationToken = default) => inner.GetAsync(id, cancellationToken);

        public Task<bool> ExistsAsync(DeviceProfileId id, CancellationToken cancellationToken = default) => inner.ExistsAsync(id, cancellationToken);

        public void Insert(DeviceProfile aggregate) => inner.Insert(aggregate);

        public void Remove(DeviceProfile aggregate) => inner.Remove(aggregate);

        public Task<bool> IsTakenAsync(LogicalDeviceName key, CancellationToken cancellationToken = default) => inner.IsTakenAsync(key, cancellationToken);
    }
}
