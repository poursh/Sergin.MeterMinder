using System.Collections.Concurrent;
using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Events;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device model profile's slices through <see cref="ISerginDispatcher"/>, and the fan-out to the model's device profiles
/// in the same save: a standard change judges every device again and renames none, a changed default key resets only the
/// push counters of the devices that inherit it (all or nothing with the model's own change), a cleared default leaves its
/// inheritors Pending, each command needs its own permission, and the list shows and filters what the pages show.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfileCommandTests(SerginWebApiFactory<Program> factory)
{
    private readonly DeviceProfileCommandTests devices = new(factory);

    [Fact]
    public async Task Update_StandardToFid2_ReassessesDevices()
    {
        (_, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        Guid device = await OpenDeviceAsync(model, "meter-7", RandomTitle());
        Assert.Equal(DeviceProfileStatus.Ready, (await devices.LoadAsync(device)).Status);

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent =
            await SendAsync(new UpdateDeviceModelProfileCommand(await ProfileIdOfAsync(model), Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile stored = await devices.LoadAsync(device);
        Assert.Equal(DeviceProfileStatus.Pending, stored.Status);
        Assert.Equal(DeviceProfilePendingReason.NameInvalidForStandard, stored.PendingReason);
        Assert.Equal(new LogicalDeviceName("meter-7"), stored.LogicalDeviceName);
    }

    [Fact]
    public async Task Update_StandardToFid2_ValidName_DerivesTitle()
    {
        (_, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        Guid device = await OpenDeviceAsync(model, name.Value, RandomTitle());

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent =
            await SendAsync(new UpdateDeviceModelProfileCommand(await ProfileIdOfAsync(model), Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile stored = await devices.LoadAsync(device);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Equal(Fid2Standard.Derive(name), stored.SystemTitle);
        Assert.Equal(name, stored.LogicalDeviceName);
    }

    // Review Focus 2: the title a standard change derives may be held by a profile on another model, which entered it under
    // Generic. The device is then Pending without a title, and the model's save still succeeds.
    [Fact]
    public async Task StandardChange_DerivedTitleHeldElsewhere_PendingSystemTitleInUse()
    {
        var name = new LogicalDeviceName("SRG0010710000077");
        (_, Guid elsewhere) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        await OpenDeviceAsync(elsewhere, $"gen-{RandomNumberGenerator.GetHexString(8)}", Fid2Standard.Derive(name));
        (_, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        Guid device = await OpenDeviceAsync(model, name.Value, RandomTitle());

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent =
            await SendAsync(new UpdateDeviceModelProfileCommand(await ProfileIdOfAsync(model), Fid2Standard.StandardCode, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile stored = await devices.LoadAsync(device);
        Assert.Equal(DeviceProfileStatus.Pending, stored.Status);
        Assert.Equal(DeviceProfilePendingReason.SystemTitleInUse, stored.PendingReason);
        Assert.Null(stored.SystemTitle);
        Assert.Equal(Fid2Standard.StandardCode, (await LoadModelAsync(model)).Standard);
    }

    [Fact]
    public async Task SetDefaultKeys_ResetsOnlyInheritingCounters_Atomically()
    {
        // All or nothing first: a save that fails (the inheriting device moved on meanwhile, so its version is stale) leaves
        // the model's key and both counters as they were.
        (Guid profile, Guid model, Guid inheriting, Guid own) = await ModelWithTwoCountedDevicesAsync();
        DeviceKey before = (await LoadModelAsync(model)).EncryptionKey!;
        var race = new BumpVersionOnce(inheriting);
        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(race);
            services.AddTransient<INotificationHandler<DomainEventNotification<DeviceModelProfileChanged>>, BumpVersionAfterFanOut>();
        }));

        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> failed =
            await SendAsync(new SetDefaultKeysCommand(new DeviceModelProfileId(profile), RandomKeyHex(), null, null), host);

        Assert.True(failed.IsError);
        Assert.True(race.Ran);
        Assert.Equal(before, (await LoadModelAsync(model)).EncryptionKey);
        Assert.Equal(5u, (await devices.LoadAsync(inheriting)).HighestPushCounter);
        Assert.Equal(5u, (await devices.LoadAsync(own)).HighestPushCounter);

        // The same change saved: only the device that inherits the encryption key forgets its counter.
        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> sent =
            await SendAsync(new SetDefaultKeysCommand(new DeviceModelProfileId(profile), RandomKeyHex(), null, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.NotEqual(before, (await LoadModelAsync(model)).EncryptionKey);
        Assert.Null((await devices.LoadAsync(inheriting)).HighestPushCounter);
        Assert.Equal(5u, (await devices.LoadAsync(own)).HighestPushCounter);
        Assert.Equal(DeviceProfileStatus.Ready, (await devices.LoadAsync(inheriting)).Status);
    }

    [Fact]
    public async Task SetDefaultKeys_SameValue_KeepsCounters()
    {
        (Guid profile, Guid model, Guid inheriting, Guid own) = await ModelWithTwoCountedDevicesAsync();
        DeviceModelProfile stored = await LoadModelAsync(model);

        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> sent = await SendAsync(new SetDefaultKeysCommand(
            new DeviceModelProfileId(profile),
            Convert.ToHexString(stored.EncryptionKey!.Value),
            Convert.ToHexString(stored.AuthenticationKey!.Value),
            null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Equal(5u, (await devices.LoadAsync(inheriting)).HighestPushCounter);
        Assert.Equal(5u, (await devices.LoadAsync(own)).HighestPushCounter);
    }

    // Carried from Task 4: a device profile on the model whose keys this host cannot read is left out of the fan-out (and
    // logged), so it cannot fail the model's save; the other devices are still carried along.
    [Fact]
    public async Task SetDefaultKeys_ADeviceWithUnreadableKeys_DoesNotFailTheSave()
    {
        (Guid profile, Guid model, Guid inheriting, Guid own) = await ModelWithTwoCountedDevicesAsync();
        await OverwriteEncryptionKeyAsync(own, RandomNumberGenerator.GetBytes(64));

        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> sent =
            await SendAsync(new SetDefaultKeysCommand(new DeviceModelProfileId(profile), RandomKeyHex(), null, null));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Null((await devices.LoadAsync(inheriting)).HighestPushCounter);
        Assert.NotNull((await LoadModelAsync(model)).EncryptionKey);
    }

    // The device the fan-out leaves out is named in a warning, so an operator can find it: it misses this change's counter
    // reset and judging until its keys can be read again.
    [Fact]
    public async Task SetDefaultKeys_ADeviceWithUnreadableKeys_IsNamedInAWarning()
    {
        (Guid profile, _, _, Guid own) = await ModelWithTwoCountedDevicesAsync();
        await OverwriteEncryptionKeyAsync(own, RandomNumberGenerator.GetBytes(64));
        ConcurrentQueue<string> warnings = new();
        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoggerProvider>(new WarningCollector(warnings))));

        ErrorOr<Versioned<SetDefaultKeysCommandResponse>> sent =
            await SendAsync(new SetDefaultKeysCommand(new DeviceModelProfileId(profile), RandomKeyHex(), null, null), host);

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        Assert.Contains(warnings, message => message.Contains("device-communication.keys.unreadable", StringComparison.Ordinal)
            && message.Contains(own.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ClearDefaultKey_InheritingDevicesBecomePending()
    {
        (Guid profile, _, Guid inheriting, Guid own) = await ModelWithTwoCountedDevicesAsync();

        ErrorOr<Versioned<ClearDefaultKeyCommandResponse>> sent =
            await SendAsync(new ClearDefaultKeyCommand(new DeviceModelProfileId(profile), DeviceKeyKind.Encryption));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile pending = await devices.LoadAsync(inheriting);
        Assert.Equal(DeviceProfileStatus.Pending, pending.Status);
        Assert.Equal(DeviceProfilePendingReason.KeyMissing, pending.PendingReason);
        Assert.Null(pending.HighestPushCounter);
        DeviceProfile ready = await devices.LoadAsync(own);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Equal(5u, ready.HighestPushCounter);
    }

    [Fact]
    public async Task Commands_RequireTheirPermissions()
    {
        (Guid profile, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, DeviceModelProfilePermissions.Read.Permission);
        var id = new DeviceModelProfileId(profile);

        ErrorOr<UpdateDeviceModelProfileCommandResponse> update =
            await tree.TrySendAsync(new UpdateDeviceModelProfileCommand(id, Fid2Standard.StandardCode, null), reader);
        ErrorOr<SetDefaultKeysCommandResponse> setKeys =
            await tree.TrySendAsync(new SetDefaultKeysCommand(id, RandomKeyHex(), null, null), reader);
        ErrorOr<ClearDefaultKeyCommandResponse> clearKey =
            await tree.TrySendAsync(new ClearDefaultKeyCommand(id, DeviceKeyKind.Master), reader);

        Assert.Equal(ErrorType.Forbidden, update.FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, setKeys.FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, clearKey.FirstError.Type);
        Assert.Equal(
            ErrorType.Forbidden, (await tree.TrySendAsync(new SetDefaultPasswordCommand(id, "secret"), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new ClearDefaultPasswordCommand(id), reader)).FirstError.Type);
        DeviceModelProfile stored = await LoadModelAsync(model);
        Assert.Equal(DeviceStandardCode.Generic, stored.Standard);
        Assert.NotNull(stored.MasterKey);
        Assert.Null(stored.Password);
    }

    [Fact]
    public async Task Goldcard_standard_is_refused_on_a_meter_model()
    {
        (_, _, Guid model, _) = await ModelFromDeviceManagementAsync();

        await AssertGoldcardRefusedAsync(model);
    }

    // Nothing says yet that the model is a gateway's.
    [Fact]
    public async Task Goldcard_standard_is_refused_on_a_model_with_no_copy()
    {
        (_, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, null, null, null);

        await AssertGoldcardRefusedAsync(model);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData(null)]
    public async Task Unknown_or_missing_standard_is_a_validation_error(string? standard)
    {
        (_, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, null, null, null);

        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent = await SendAsync(new UpdateDeviceModelProfileCommand(
            await ProfileIdOfAsync(model), standard is null ? null! : new DeviceStandardCode(standard), null));

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateDeviceModelProfileCommand.Standard), error.Code);
        Assert.NotEmpty(error.Description);
        Assert.Equal(DeviceStandardCode.Generic, (await LoadModelAsync(model)).Standard);
    }

    [Fact]
    public async Task Goldcard_standard_reads_back_in_list_detail_and_cosem_page()
    {
        (Guid manufacturer, string manufacturerName, _, _) = await ModelFromDeviceManagementAsync();
        Guid model = await AddModelAsync(manufacturer, DeviceKind.Gateway);
        DeviceModelProfileId profile = await ProfileIdOfAsync(model);
        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent =
            await SendAsync(new UpdateDeviceModelProfileCommand(profile, GoldcardDcuStandard.StandardCode, null));
        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, $"device-{Guid.CreateVersion7()}");
        DeviceProfileId deviceProfile = (await devices.WaitForLiveProfileAsync(device)).Id;

        GetDeviceModelProfileListItem item = Assert.Single((await ListAsync(new Term(manufacturerName), "goldcard-dcu")).Data);
        ErrorOr<DeviceModelProfileQueryResponse> detail = await dispatcher.SendAsync(new GetDeviceModelProfileByIdQueryCommand(profile));
        ErrorOr<DeviceProfileQueryResponse> deviceDetail = await dispatcher.SendAsync(new GetDeviceProfileByIdQueryCommand(deviceProfile));
        ErrorOr<CosemPageResponse> page = await dispatcher.SendAsync(new GetCosemPageQueryCommand(device));

        Assert.Equal(model, item.DeviceModelId);
        Assert.Equal(GoldcardDcuStandard.StandardCode, item.Standard);
        Assert.Equal(GoldcardDcuStandard.StandardCode, detail.Value.Standard);
        Assert.Equal(GoldcardDcuStandard.StandardCode, deviceDetail.Value.Standard);
        Assert.Equal(GoldcardDcuStandard.StandardCode, page.Value.Standard);
    }

    [Fact]
    public async Task List_ShowsModelManufacturerStandardAndKeysSet()
    {
        (_, string manufacturerName, Guid model, string modelName) = await ModelFromDeviceManagementAsync();
        Guid profile = (await ProfileIdOfAsync(model)).Value;
        await SendAsync(new SetDefaultKeysCommand(new DeviceModelProfileId(profile), RandomKeyHex(), null, RandomKeyHex()));

        ListQueryResponse<GetDeviceModelProfileListItem> listed = await ListAsync(new Term(modelName));

        GetDeviceModelProfileListItem item = Assert.Single(listed.Data);
        Assert.Equal(profile, item.Id);
        Assert.Equal(model, item.DeviceModelId);
        Assert.Equal(modelName, item.ModelName);
        Assert.Equal(manufacturerName, item.ManufacturerName);
        Assert.Equal(DeviceStandardCode.Generic, item.Standard);
        Assert.True(item.EncryptionKeySet);
        Assert.False(item.AuthenticationKeySet);
        Assert.True(item.MasterKeySet);
        Assert.Equal(1, listed.Total);
    }

    [Fact]
    public async Task List_FiltersByStandard()
    {
        (Guid manufacturer, string manufacturerName, Guid fid2Model, _) = await ModelFromDeviceManagementAsync();
        await SendAsync(new UpdateDeviceModelProfileCommand(await ProfileIdOfAsync(fid2Model), Fid2Standard.StandardCode, null));
        Guid genericModel = await AddModelAsync(manufacturer);

        ListQueryResponse<GetDeviceModelProfileListItem> fid2 = await ListAsync(new Term(manufacturerName), "fid2");
        ListQueryResponse<GetDeviceModelProfileListItem> generic = await ListAsync(new Term(manufacturerName), "generic");

        Assert.Equal(fid2Model, Assert.Single(fid2.Data).DeviceModelId);
        Assert.Equal(Fid2Standard.StandardCode, fid2.Data.Single().Standard);
        Assert.Equal(genericModel, Assert.Single(generic.Data).DeviceModelId);
    }

    [Fact]
    public async Task GetOne_CountsTheLiveDevicesOnTheModel()
    {
        (Guid profile, Guid model) = await OpenModelAsync(DeviceStandardCode.Generic, NewKey(), NewKey(), NewKey());
        await OpenDeviceAsync(model, $"gen-{RandomNumberGenerator.GetHexString(8)}", RandomTitle());
        await OpenDeviceAsync(model, $"gen-{RandomNumberGenerator.GetHexString(8)}", RandomTitle());
        using IServiceScope scope = factory.Services.CreateScope();

        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(profile)));

        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.Equal(2, loaded.Value.Value.DeviceCount);
        Assert.True(loaded.Value.Value.EncryptionKeySet);
        Assert.Null(loaded.Value.Value.ModelName);
    }

    /// <summary>
    /// A FID2 model with three default keys and two Ready devices on it, each with counter 5: one inherits every key, the other
    /// holds its own encryption key.
    /// </summary>
    private async Task<(Guid Profile, Guid Model, Guid Inheriting, Guid Own)> ModelWithTwoCountedDevicesAsync()
    {
        (Guid profile, Guid model) = await OpenModelAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid inheriting = await OpenDeviceAsync(model, DeviceProfileCommandTests.UniqueFid2Name(), title: null);
        Guid own = await OpenDeviceAsync(model, DeviceProfileCommandTests.UniqueFid2Name(), title: null, ownEncryption: NewKey());
        Assert.Equal(DeviceProfileStatus.Ready, (await devices.LoadAsync(inheriting)).Status);
        Assert.Equal(DeviceProfileStatus.Ready, (await devices.LoadAsync(own)).Status);
        await AcceptCounterAsync(inheriting, 5);
        await AcceptCounterAsync(own, 5);

        return (profile, model, inheriting, own);
    }

    /// <summary>A model profile on a new model reference (no copy row, so no names), saved alone.</summary>
    internal async Task<(Guid Profile, Guid Model)> OpenModelAsync(
        DeviceStandardCode standard, DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);
        model.SetDefaultKeys(encryption, authentication, master);
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return (model.Id.Value, modelId.Value);
    }

    private async Task<Guid> OpenDeviceAsync(Guid model, string name, SystemTitle? title, DeviceKey? ownEncryption = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), new DeviceModelReference(model), new LogicalDeviceName(name));

        if (title is not null)
        {
            profile.EnterSystemTitle(title);
        }

        if (ownEncryption is not null)
        {
            profile.SetKeys(ownEncryption, null, null, model: null);
        }

        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    /// <summary>A model added through DeviceManagement, whose events open its model profile and copy its names.</summary>
    private async Task<(Guid Manufacturer, string ManufacturerName, Guid Model, string ModelName)> ModelFromDeviceManagementAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        (Guid manufacturer, string manufacturerName, Guid model, string modelName) =
            await DeviceProfileCommandTests.CreateNamedModelAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await WaitForModelProfileAsync(factory, model);

        return (manufacturer, manufacturerName, model, modelName);
    }

    // A second model of the manufacturer, added through DeviceManagement.
    private async Task<Guid> AddModelAsync(Guid manufacturer, DeviceKind kind = DeviceKind.Meter)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<AddDeviceModelCommandResponse> added = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAtManufacturerVersionAsync(
                manufacturer,
                new AddDeviceModelCommand(new ManufacturerId(manufacturer), new DeviceModelName($"model-{Guid.CreateVersion7()}"), kind));
        Assert.False(added.IsError, added.IsError ? added.FirstError.Description : string.Empty);
        await WaitForModelProfileAsync(factory, added.Value.Id);

        return added.Value.Id;
    }

    /// <summary>Relays DeviceManagement's outbox until the model's profile is open in the Connector; answers its id.</summary>
    internal static async Task<Guid> WaitForModelProfileAsync(WebApplicationFactory<Program> factory, Guid modelId)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        IOutboxRelaySource dc = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dc");
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            using (IServiceScope scope = factory.Services.CreateScope())
            {
                if (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
                        .GetByModelAsync(new DeviceModelReference(modelId)) is { } profile)
                {
                    return profile.Id.Value;
                }
            }

            await dm.RelayOnceAsync(CancellationToken.None);
            await dc.RelayOnceAsync(CancellationToken.None);
            Assert.True(DateTime.UtcNow < deadline, "The model event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private async Task AssertGoldcardRefusedAsync(Guid model)
    {
        ErrorOr<Versioned<UpdateDeviceModelProfileCommandResponse>> sent =
            await SendAsync(new UpdateDeviceModelProfileCommand(await ProfileIdOfAsync(model), GoldcardDcuStandard.StandardCode, null));

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateDeviceModelProfileCommand.Standard), error.Code);
        Assert.Equal("Goldcard DCU is only for gateway/DCU models.", error.Description);
        Assert.Equal(DeviceStandardCode.Generic, (await LoadModelAsync(model)).Standard);
    }

    private async Task<DeviceModelProfileId> ProfileIdOfAsync(Guid model) => (await LoadModelAsync(model)).Id;

    private async Task<DeviceModelProfile> LoadModelAsync(Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(model))
            ?? throw new InvalidOperationException($"Model {model} has no live profile.");
    }

    private Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(ICommand<TResponse> command) => SendAsync(command, factory);

    // Sent at the version the model profile has now, as its detail page would hold it.
    private static async Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(ICommand<TResponse> command, WebApplicationFactory<Program> host)
    {
        using IServiceScope scope = host.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = command switch
        {
            UpdateDeviceModelProfileCommand update => update.Id.Value,
            SetDefaultKeysCommand setKeys => setKeys.Id.Value,
            ClearDefaultKeyCommand clearKey => clearKey.Id.Value,
            _ => throw new ArgumentException($"{command.GetType().Name} is not a model profile command.", nameof(command)),
        };
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(new DeviceModelProfileId(id)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return await dispatcher.SendVersionedAsync(command, loaded.Value.Version);
    }

    private async Task<ListQueryResponse<GetDeviceModelProfileListItem>> ListAsync(Term term, string? standard = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<ListQueryResponse<GetDeviceModelProfileListItem>> listed = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetDeviceModelProfileListQueryCommand(
                Paggination.Create(50, 1),
                term,
                standard is null ? null : Filtering.Create($$"""[{"id":"standard","value":"{{standard}}","mode":"equals"}]""")));
        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);

        return listed.Value;
    }

    private async Task AcceptCounterAsync(Guid profile, uint counter)
    {
        var directory = new EfDeviceDirectory(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            TestStandards.Registry,
            Options.Create(new ConnectorListenerOptions()),
            NullLogger<EfDeviceDirectory>.Instance);

        Assert.True(await directory.TryAcceptPushCounterAsync(profile, counter, CancellationToken.None));
        Assert.Equal(counter, (await devices.LoadAsync(profile)).HighestPushCounter);
    }

    private async Task OverwriteEncryptionKeyAsync(Guid profile, byte[] value)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "UPDATE dc.device_profile SET encryption_key = @value WHERE id = @id;";
        AddParameter(command, "value", value);
        AddParameter(command, "id", profile);
        await command.ExecuteNonQueryAsync();
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static string RandomKeyHex() => Convert.ToHexString(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static SystemTitle RandomTitle() => new(RandomNumberGenerator.GetBytes(SystemTitle.Length));

    private sealed class WarningCollector(ConcurrentQueue<string> messages) : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new Collecting(messages);

        public void Dispose()
        {
        }

        private sealed class Collecting(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel >= LogLevel.Warning)
                {
                    messages.Enqueue(formatter(state, exception));
                }
            }
        }
    }

    /// <summary>Which device profile the racing handler moves on, and whether it has.</summary>
    private sealed class BumpVersionOnce(Guid profile)
    {
        private int ran;

        public Guid Profile { get; } = profile;

        public bool Ran => Volatile.Read(ref ran) == 1;

        public bool TryRun() => Interlocked.Exchange(ref ran, 1) == 0;
    }

    /// <summary>
    /// Registered after the module's handlers, so it runs once the fan-out has loaded and changed the device profiles: it
    /// writes a new version to one of them from another connection, as an accepted push would, so the save that follows is
    /// stale for that row.
    /// </summary>
    private sealed class BumpVersionAfterFanOut(BumpVersionOnce race, IDbConnectionFactory connections)
        : IDomainEventHandler<DeviceModelProfileChanged>
    {
        public async Task Handle(DeviceModelProfileChanged domainEvent, CancellationToken cancellationToken)
        {
            if (!race.TryRun())
            {
                return;
            }

            using DbConnection connection = await connections.CreateConnectionAsync();
            await using DbCommand command = connection.CreateCommand();
            command.CommandText = "UPDATE dc.device_profile SET row_version = gen_random_uuid() WHERE id = @id;";
            AddParameter(command, "id", race.Profile);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
