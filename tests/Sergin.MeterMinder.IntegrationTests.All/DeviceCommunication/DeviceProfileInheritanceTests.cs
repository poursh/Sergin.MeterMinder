using System.Data.Common;
using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.SharedKernel.Application.Commands;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Infrastructure.Data.EFCore.Outbox;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Runtime;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A device profile inherits its keys (and its connection profile) from its model profile while it holds none of its own, and
/// its status is stored, re-run in every save that changes it: opened from DeviceManagement's devices with no connection
/// profile needed, judged against its model's standard even when that model profile is added in the same save, and its push
/// counter forgotten whenever its effective encryption or authentication key changes.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileInheritanceTests(SerginWebApiFactory<Program> factory)
{
    private const string KeyD = "303132333435363738393A3B3C3D3E3F";

    private readonly DeviceManagementCopyTests copy = new(factory);
    private readonly DeviceProfileCommandTests commands = new(factory);

    [Fact]
    public async Task Created_OnFid2ModelWithDefaultKeys_IsReady()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        await WaitForModelProfileAsync(model);
        await ChangeModelAsync(model, m =>
        {
            m.Update(Fid2Standard.StandardCode, null);
            m.SetDefaultKeys(NewKey(), NewKey(), NewKey());
        });
        const string deviceIdText = "SRG0010710000042";

        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, deviceIdText);
        DeviceProfile profile = await commands.WaitForLiveProfileAsync(device);

        var name = new LogicalDeviceName(deviceIdText);
        Assert.Equal(name, profile.LogicalDeviceName);
        Assert.Equal(model, profile.DeviceModelId?.Value);
        Assert.Equal("Ready", await ScalarAsync<string>("SELECT status FROM dc.device_profile WHERE id = @id;", profile.Id.Value));
        Assert.Equal(Fid2Standard.Derive(name), profile.SystemTitle);
        Assert.Null(profile.EncryptionKey);
        Assert.Null(profile.ConnectionProfileId);
    }

    [Fact]
    public async Task Created_OnGenericModel_NoPrefill_PendingNoName()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        await WaitForModelProfileAsync(model);

        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, DeviceProfileCommandTests.UniqueFid2Name());
        DeviceProfile profile = await commands.WaitForLiveProfileAsync(device);

        Assert.Null(profile.LogicalDeviceName);
        Assert.Null(profile.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);
        Assert.Equal(DeviceProfilePendingReason.NoName, profile.PendingReason);
    }

    [Fact]
    public async Task Created_WithNoDefaultConnectionProfile_OpensPending()
    {
        // No record is the default: a create used to throw and be retried until one was.
        await commands.ExecuteAsync("UPDATE dc.connection_profile SET is_default = false WHERE is_default;");
        var device = Guid.CreateVersion7();

        await copy.DeliverAsync("dm.device.created.v1", new DeviceCreatedIntegrationEvent(
            Guid.CreateVersion7(), DateTime.UtcNow, device, $"device-{Guid.CreateVersion7()}", Guid.CreateVersion7()));

        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile? profile = await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(device));
        Assert.NotNull(profile);
        Assert.Null(profile.ConnectionProfileId);
        Assert.Equal(DeviceProfileStatus.Pending, profile.Status);
        Assert.Equal(DeviceProfilePendingReason.NoName, profile.PendingReason);
    }

    [Fact]
    public async Task Reassess_SeesModelProfileAddedInTheSameSave()
    {
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());

        Guid profile = await OpenOnNewModelAsync(name, Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Null(stored.PendingReason);
        Assert.Equal(Fid2Standard.Derive(name), stored.SystemTitle);
    }

    [Fact]
    public async Task Update_EnteredTitleUnderFid2_Refused()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        DeviceProfile before = await commands.LoadAsync(profile);

        Assert.NotEqual(new SystemTitle(Convert.FromHexString("0102030405060708")), before.SystemTitle);

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> sent = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), null, "0102030405060708", null), profile);

        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateDeviceProfileCommand.SystemTitleHex), error.Code);
        Assert.Equal(DeviceProfileTexts.SystemTitleDerived.Default, error.Description);
        DeviceProfile after = await commands.LoadAsync(profile);
        Assert.Equal(before.SystemTitle, after.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Ready, after.Status);

        // A blank title keeps the derived one, and is accepted.
        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> blank = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), null, " ", null), profile);
        Assert.False(blank.IsError, blank.IsError ? blank.FirstError.Description : string.Empty);
        Assert.Equal(before.SystemTitle, (await commands.LoadAsync(profile)).SystemTitle);
    }

    // The generated edit form fills every field from the record, so a FID2 profile's form sends its stored, derived title
    // back unchanged; with a new name and a connection profile chosen, that save must pass and apply both.
    [Fact]
    public async Task Update_Fid2AsTheEditFormSendsIt_IsAccepted()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        DeviceProfile before = await commands.LoadAsync(profile);
        Assert.NotNull(before.SystemTitle);
        using IServiceScope scope = factory.Services.CreateScope();
        Guid named = await DeviceProfileCommandTests.CreateSettingsAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), isDefault: false);
        var renamed = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> sent = await SendAsync(
            new UpdateDeviceProfileCommand(
                new DeviceProfileId(profile), renamed, Convert.ToHexString(before.SystemTitle.Value), new ConnectionProfileId(named)),
            profile);

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Description : string.Empty);
        DeviceProfile after = await commands.LoadAsync(profile);
        Assert.Equal(renamed, after.LogicalDeviceName);
        Assert.Equal(named, after.ConnectionProfileId?.Value);
        Assert.Equal(Fid2Standard.Derive(renamed), after.SystemTitle);
        Assert.Equal(DeviceProfileStatus.Ready, after.Status);

        // The same form saved again, name unchanged, in lower case as a person might type it: still accepted.
        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> again = await SendAsync(
            new UpdateDeviceProfileCommand(
                new DeviceProfileId(profile), renamed, Convert.ToHexString(after.SystemTitle!.Value).ToLowerInvariant(), new ConnectionProfileId(named)),
            profile);
        Assert.False(again.IsError, again.IsError ? again.FirstError.Description : string.Empty);
    }

    // An inheriting profile's record carries no connection profile, so the edit form's untouched picker holds null (the
    // picker writes a value only when a person picks an option, and every option is a real record): the request built from
    // it keeps the nullable parameter null, never ConnectionProfileId(Guid.Empty), which MustExistIn would refuse.
    [Fact]
    public void EditFormRequest_WithThePickerUntouched_NamesNoConnectionProfile()
    {
        var id = Guid.CreateVersion7();
        Func<Guid, IReadOnlyDictionary<string, object?>, object> build = RequestFactory.ForForm(typeof(UpdateDeviceProfileCommand));

        var command = (UpdateDeviceProfileCommand)build(id, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(UpdateDeviceProfileCommand.LogicalDeviceName)] = "SRG0010710000001",
            [nameof(UpdateDeviceProfileCommand.SystemTitleHex)] = null,
            [nameof(UpdateDeviceProfileCommand.ConnectionProfileId)] = null,
        });

        Assert.Equal(id, command.Id.Value);
        Assert.Null(command.ConnectionProfileId);
        Assert.Null(command.SystemTitleHex);
    }

    [Fact]
    public async Task Update_GenericWithEnteredTitle_BecomesReady()
    {
        Guid profile = await OpenOnNewModelAsync(name: null, DeviceStandardCode.Generic, null, null, null);
        await commands.SetKeysAsync(profile, DeviceProfileCommandTests.KeyA, DeviceProfileCommandTests.KeyB, DeviceProfileCommandTests.KeyC);
        Assert.Equal(DeviceProfilePendingReason.NoName, (await commands.LoadAsync(profile)).PendingReason);
        string name = $"gen-{RandomNumberGenerator.GetHexString(12)}";
        byte[] title = RandomNumberGenerator.GetBytes(SystemTitle.Length);

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> named = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), new LogicalDeviceName(name), null, null), profile);
        Assert.False(named.IsError, named.IsError ? named.FirstError.Description : string.Empty);
        Assert.Equal(DeviceProfilePendingReason.NoSystemTitle, (await commands.LoadAsync(profile)).PendingReason);

        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> titled = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), null, Convert.ToHexString(title), null), profile);
        Assert.False(titled.IsError, titled.IsError ? titled.FirstError.Description : string.Empty);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Equal(new LogicalDeviceName(name), stored.LogicalDeviceName);
        Assert.Equal(new SystemTitle(title), stored.SystemTitle);
    }

    [Fact]
    public async Task ClearKey_FallsBackToModelDefault()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await commands.SetKeysAsync(profile, KeyD, null, null);
        await AcceptCounterAsync(profile, 5);

        ErrorOr<Versioned<ClearDeviceKeyCommandResponse>> cleared = await SendAsync(
            new ClearDeviceKeyCommand(new DeviceProfileId(profile), DeviceKeyKind.Encryption), profile);

        Assert.False(cleared.IsError, cleared.IsError ? cleared.FirstError.Description : string.Empty);
        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Null(stored.EncryptionKey);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Null(stored.HighestPushCounter);
    }

    // The edit form's picker cannot be emptied, so this transition is how a profile goes back to its model's connection profile.
    [Fact]
    public async Task ClearConnectionProfile_ReturnsToInheriting()
    {
        Guid profile = await OpenOnNewModelAsync(name: null, DeviceStandardCode.Generic, null, null, null);
        using IServiceScope scope = factory.Services.CreateScope();
        Guid named = await DeviceProfileCommandTests.CreateSettingsAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(), isDefault: false);
        ErrorOr<Versioned<UpdateDeviceProfileCommandResponse>> updated = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), null, null, new ConnectionProfileId(named)), profile);
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);
        Assert.Equal(named, (await commands.LoadAsync(profile)).ConnectionProfileId?.Value);

        ErrorOr<Versioned<ClearDeviceConnectionProfileCommandResponse>> cleared = await SendAsync(
            new ClearDeviceConnectionProfileCommand(new DeviceProfileId(profile)), profile);

        Assert.False(cleared.IsError, cleared.IsError ? cleared.FirstError.Description : string.Empty);
        Assert.Null((await commands.LoadAsync(profile)).ConnectionProfileId);
    }

    [Fact]
    public async Task SetKeys_SameAsEffective_KeepsCounter()
    {
        DeviceKey encryption = NewKey();
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, encryption, NewKey(), NewKey());
        await AcceptCounterAsync(profile, 5);

        await commands.SetKeysAsync(profile, Convert.ToHexString(encryption.Value), null, null);

        Assert.Equal(5u, (await commands.LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task SetKeys_DifferentFromEffective_ForgetsCounter()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await AcceptCounterAsync(profile, 5);

        await commands.SetKeysAsync(profile, null, KeyD, null);

        Assert.Null((await commands.LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task ClearKey_DifferentFromModel_ForgetsCounter()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await commands.SetKeysAsync(profile, null, KeyD, null);
        await AcceptCounterAsync(profile, 5);

        await ClearKeyAsync(profile, DeviceKeyKind.Authentication);

        Assert.Null((await commands.LoadAsync(profile)).HighestPushCounter);
    }

    [Fact]
    public async Task ClearKey_SameAsModel_KeepsCounter()
    {
        DeviceKey authentication = NewKey();
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), authentication, NewKey());
        await commands.SetKeysAsync(profile, null, Convert.ToHexString(authentication.Value), null);
        await AcceptCounterAsync(profile, 5);

        await ClearKeyAsync(profile, DeviceKeyKind.Authentication);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Null(stored.AuthenticationKey);
        Assert.Equal(5u, stored.HighestPushCounter);
    }

    [Fact]
    public async Task MoveToModel_InheritingDifferentDefaults_ForgetsCounter()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid other = await OpenModelProfileAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await AcceptCounterAsync(profile, 5);

        await MoveAsync(profile, other);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(other, stored.DeviceModelId?.Value);
        Assert.Null(stored.HighestPushCounter);
    }

    [Fact]
    public async Task MoveToModel_OwnKeys_KeepsCounter()
    {
        Guid profile = await OpenOnNewModelAsync(
            new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await commands.SetKeysAsync(profile, KeyD, DeviceProfileCommandTests.KeyA, null);
        Guid other = await OpenModelProfileAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        await AcceptCounterAsync(profile, 5);

        await MoveAsync(profile, other);

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(other, stored.DeviceModelId?.Value);
        Assert.Equal(5u, stored.HighestPushCounter);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
    }

    [Fact]
    public async Task DeviceUpdated_ModelMove_RepointsAndAppliesCounterRule()
    {
        Guid first = await OpenModelProfileAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        Guid second = await OpenModelProfileAsync(Fid2Standard.StandardCode, NewKey(), NewKey(), NewKey());
        var device = Guid.CreateVersion7();
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        DateTime at = DateTime.UtcNow;
        await copy.DeliverAsync("dm.device.created.v1", new DeviceCreatedIntegrationEvent(Guid.CreateVersion7(), at, device, name, first));
        DeviceProfile opened = await LoadByDeviceAsync(device);
        Assert.Equal(DeviceProfileStatus.Ready, opened.Status);
        await AcceptCounterAsync(opened.Id.Value, 5);

        await copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
            Guid.CreateVersion7(), at.AddSeconds(1), device, name, second));

        Assert.Equal(second, await ScalarAsync<Guid>("SELECT device_model_id FROM dc.device_profile WHERE id = @id;", opened.Id.Value));
        Assert.Null(await ScalarAsync<long?>("SELECT highest_push_counter FROM dc.device_profile WHERE id = @id;", opened.Id.Value));
    }

    // A tracked profile moved to another model earlier in the unit of work is still stored on the old one; the repository
    // answers with what the unit of work holds, so the old model's devices no longer include it.
    [Fact]
    public async Task GetByModel_AProfileMovedAwayInTheUnitOfWork_IsNotReturned()
    {
        Guid profile = await OpenOnNewModelAsync(new LogicalDeviceName($"gen-{RandomNumberGenerator.GetHexString(8)}"), DeviceStandardCode.Generic, null, null, null);
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        DeviceProfile loaded = (await profiles.GetAsync(new DeviceProfileId(profile)))!;
        DeviceModelReference from = loaded.DeviceModelId!;

        loaded.MoveToModel(new DeviceModelReference(Guid.CreateVersion7()), null, null);

        Assert.DoesNotContain(await profiles.GetByModelAsync(from), p => p.Id.Value == profile);
    }

    /// <summary>A model profile and a device profile on it, inserted together and saved once.</summary>
    private async Task<Guid> OpenOnNewModelAsync(
        LogicalDeviceName? name, DeviceStandardCode standard, DeviceKey? encryption, DeviceKey? authentication, DeviceKey? master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);
        model.SetDefaultKeys(encryption, authentication, master);
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        var profile = DeviceProfile.Open(new DeviceReference(await new DeviceProfileCommandTests(factory).ReachableDeviceAsync()), modelId, name);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return profile.Id.Value;
    }

    private async Task<Guid> OpenModelProfileAsync(DeviceStandardCode standard, DeviceKey encryption, DeviceKey authentication, DeviceKey master)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);
        model.SetDefaultKeys(encryption, authentication, master);
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return modelId.Value;
    }

    private async Task MoveAsync(Guid profile, Guid model)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceModelProfileRepository models = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        DeviceProfile loaded = (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(profile)))!;
        DeviceModelProfile? from = await models.GetByModelAsync(loaded.DeviceModelId!);
        var to = new DeviceModelReference(model);

        loaded.MoveToModel(to, from, await models.GetByModelAsync(to));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task ChangeModelAsync(Guid model, Action<DeviceModelProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceModelProfile profile = (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)))!;
        change(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task ClearKeyAsync(Guid profile, DeviceKeyKind kind)
    {
        ErrorOr<Versioned<ClearDeviceKeyCommandResponse>> cleared = await SendAsync(new ClearDeviceKeyCommand(new DeviceProfileId(profile), kind), profile);
        Assert.False(cleared.IsError, cleared.IsError ? cleared.FirstError.Description : string.Empty);
    }

    private async Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(ICommand<TResponse> command, Guid profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return await dispatcher.SendVersionedAsync(command, loaded.Value.Version);
    }

    private async Task AcceptCounterAsync(Guid profile, uint counter)
    {
        var directory = new EfDeviceDirectory(
            factory.Services.GetRequiredService<IServiceScopeFactory>(),
            TestStandards.Registry,
            Options.Create(new ConnectorListenerOptions()),
            NullLogger<EfDeviceDirectory>.Instance);

        Assert.True(await directory.TryAcceptPushCounterAsync(profile, counter, CancellationToken.None));
        Assert.Equal(counter, (await commands.LoadAsync(profile)).HighestPushCounter);
    }

    private async Task<DeviceProfile> LoadByDeviceAsync(Guid device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetByDeviceAsync(new DeviceReference(device))
            ?? throw new InvalidOperationException($"Device {device} has no live profile.");
    }

    private async Task WaitForModelProfileAsync(Guid modelId)
    {
        IOutboxRelaySource dm = factory.Services.GetServices<IOutboxRelaySource>().Single(source => source.Schema == "dm");
        DateTime deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            using (IServiceScope scope = factory.Services.CreateScope())
            {
                if (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(new DeviceModelReference(modelId)) is not null)
                {
                    return;
                }
            }

            await dm.RelayOnceAsync(CancellationToken.None);
            Assert.True(DateTime.UtcNow < deadline, "The model event did not reach the Connector in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
    }

    private async Task<T?> ScalarAsync<T>(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();

        // Every statement is a literal in this class; the id goes in as a parameter.
#pragma warning disable CA2100
        command.CommandText = sql;
#pragma warning restore CA2100
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);

        object? value = await command.ExecuteScalarAsync();

        return value is null or DBNull ? default : (T)value;
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));
}
