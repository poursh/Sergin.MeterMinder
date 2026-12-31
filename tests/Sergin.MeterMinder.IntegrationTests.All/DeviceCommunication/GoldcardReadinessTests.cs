using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Devices.Events;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Events;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A Goldcard DCU signs in with one password, its own or its model's, and signs in for the meters behind it: they need no keys
/// while their gateway's model follows that standard, and are judged again in the save that changes whether it does.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GoldcardReadinessTests(SerginWebApiFactory<Program> factory)
{
    private const string OwnPassword = "own-secret";
    private const string ModelPassword = "model-secret";

    private readonly DeviceProfileCommandTests commands = new(factory);
    private readonly DeviceManagementCopyTests copy = new(factory);

    [Fact]
    public async Task Own_password_wins_over_the_models()
    {
        DeviceModelReference model = await OpenModelAsync(GoldcardDcuStandard.StandardCode, ModelPassword);
        DeviceProfile dcu = await OpenDcuAsync(model);
        Assert.Equal(DeviceProfileStatus.Ready, dcu.Status);
        Assert.Equal(new DevicePassword(ModelPassword), await EffectivePasswordAsync(dcu.Id));

        await ChangeAsync(dcu.Id, p => p.SetPassword(new DevicePassword(OwnPassword)));
        Assert.Equal(new DevicePassword(OwnPassword), await EffectivePasswordAsync(dcu.Id));

        await ChangeAsync(dcu.Id, p => p.ClearPassword());
        Assert.Equal(new DevicePassword(ModelPassword), await EffectivePasswordAsync(dcu.Id));
        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(dcu.Id.Value)).Status);
    }

    [Fact]
    public async Task Clearing_the_model_default_makes_an_inheriting_dcu_pending()
    {
        DeviceModelReference model = await OpenModelAsync(GoldcardDcuStandard.StandardCode, ModelPassword);
        DeviceProfile inheriting = await OpenDcuAsync(model);
        DeviceProfile holding = await OpenDcuAsync(model, new DevicePassword(OwnPassword));

        await ChangeModelAsync(model, m => m.ClearDefaultPassword());

        DeviceProfile pending = await commands.LoadAsync(inheriting.Id.Value);
        Assert.Equal(DeviceProfileStatus.Pending, pending.Status);
        Assert.Equal(DeviceProfilePendingReason.PasswordMissing, pending.PendingReason);
        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(holding.Id.Value)).Status);
    }

    [Fact]
    public async Task Changing_the_dcu_models_standard_rejudges_its_meters_in_the_same_save()
    {
        DeviceModelReference model = await OpenModelAsync(Fid2Standard.StandardCode);
        DeviceProfile dcu = await OpenDcuAsync(model);
        DeviceProfile meter = await OpenMeterAsync(dcu.DeviceId);
        AssertKeyMissing(meter);

        await ChangeModelAsync(model, m => m.Update(GoldcardDcuStandard.StandardCode, m.ConnectionProfileId));

        DeviceProfile ready = await commands.LoadAsync(meter.Id.Value);
        Assert.Equal(DeviceProfileStatus.Ready, ready.Status);
        Assert.Equal(Fid2Standard.Derive(ready.LogicalDeviceName!), ready.SystemTitle);

        await ChangeModelAsync(model, m => m.Update(Fid2Standard.StandardCode, m.ConnectionProfileId));

        AssertKeyMissing(await commands.LoadAsync(meter.Id.Value));
    }

    [Fact]
    public async Task Moving_the_dcu_to_another_model_rejudges_its_meters()
    {
        DeviceModelReference keys = await OpenModelAsync(DeviceStandardCode.Generic);
        DeviceModelReference password = await OpenModelAsync(GoldcardDcuStandard.StandardCode);
        DeviceProfile dcu = await OpenDcuAsync(keys);
        DeviceProfile meter = await OpenMeterAsync(dcu.DeviceId);
        DateTime at = DateTime.UtcNow;

        await MoveAsync(dcu, password, at);
        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(meter.Id.Value)).Status);

        await MoveAsync(dcu, keys, at.AddSeconds(1));
        AssertKeyMissing(await commands.LoadAsync(meter.Id.Value));
    }

    [Fact]
    public async Task Meters_judged_before_their_dcu_has_a_profile_are_rejudged_when_it_opens()
    {
        var dcuDevice = new DeviceReference(Guid.CreateVersion7());
        DeviceProfile meter = await OpenMeterAsync(dcuDevice);
        AssertKeyMissing(meter);

        await OpenDcuAsync(await OpenModelAsync(GoldcardDcuStandard.StandardCode), device: dcuDevice);

        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(meter.Id.Value)).Status);
    }

    [Fact]
    public async Task Sync_judges_a_dcu_and_its_meter_in_one_batch()
    {
        DeviceProfile dcu = await OpenDcuAsync(await OpenModelAsync(GoldcardDcuStandard.StandardCode, ModelPassword));
        DeviceProfile meter = await OpenMeterAsync(dcu.DeviceId);

        // As an older rule would have left both.
        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET status = 'Pending', pending_reason = 'KeyMissing' WHERE id IN (@dcu, @meter);",
            ("dcu", dcu.Id.Value),
            ("meter", meter.Id.Value));

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            await DeviceCommunicationSync.RunSucceededAsync(factory.Services, scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        }

        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(dcu.Id.Value)).Status);
        Assert.Equal(DeviceProfileStatus.Ready, (await commands.LoadAsync(meter.Id.Value)).Status);
    }

    // With no model profile the DCU is Generic, which signs in with keys, so its meters need their own again.
    [Fact]
    public async Task Removing_the_dcus_model_profile_makes_its_meters_pending_KeyMissing()
    {
        DeviceModelReference model = await OpenModelAsync(GoldcardDcuStandard.StandardCode, ModelPassword);
        DeviceProfile dcu = await OpenDcuAsync(model);
        DeviceProfile meter = await OpenMeterAsync(dcu.DeviceId);
        Assert.Equal(DeviceProfileStatus.Ready, meter.Status);

        await copy.DeliverAsync("dm.device-model.removed.v1", new DeviceModelRemovedIntegrationEvent(
            Guid.CreateVersion7(), DateTime.UtcNow, model.Value, Guid.CreateVersion7(), "removed"));

        Assert.Equal(DeviceProfilePendingReason.NoSystemTitle, (await commands.LoadAsync(dcu.Id.Value)).PendingReason);
        AssertKeyMissing(await commands.LoadAsync(meter.Id.Value));
    }

    // The title belongs to another live profile, so a meter that signs in itself would wait for it.
    [Fact]
    public async Task Meter_whose_title_is_in_use_is_ready_without_one_until_its_dcu_stops_signing_in()
    {
        DeviceModelReference dcuModel = await OpenModelAsync(GoldcardDcuStandard.StandardCode);
        DeviceProfile dcu = await OpenDcuAsync(dcuModel);
        var name = new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name());
        await OpenAsync(new DeviceReference(Guid.CreateVersion7()), await OpenModelAsync(DeviceStandardCode.Generic), name: null,
            p => p.EnterSystemTitle(Fid2Standard.Derive(name)));

        DeviceProfile meter = await OpenMeterAsync(dcu.DeviceId, name);
        Assert.Equal(DeviceProfileStatus.Ready, meter.Status);
        Assert.Null(meter.SystemTitle);

        await ChangeModelAsync(dcuModel, m => m.Update(DeviceStandardCode.Generic, m.ConnectionProfileId));
        Assert.Equal(DeviceProfilePendingReason.SystemTitleInUse, (await commands.LoadAsync(meter.Id.Value)).PendingReason);
    }

    [Fact]
    public async Task Gateway_lookups_answer_as_the_unit_of_work_holds_the_rows()
    {
        DeviceModelReference model = await OpenModelAsync(GoldcardDcuStandard.StandardCode);
        DeviceProfile dcu = await OpenDcuAsync(model);
        DeviceProfile stays = await OpenMeterAsync(dcu.DeviceId);
        DeviceProfile leaves = await OpenMeterAsync(dcu.DeviceId);
        DeviceProfile retires = await OpenMeterAsync(dcu.DeviceId);
        DeviceProfile elsewhere = await OpenMeterAsync(new DeviceReference(Guid.CreateVersion7()));
        var moved = new DeviceModelReference(Guid.CreateVersion7());

        using IServiceScope scope = factory.Services.CreateScope();
        IDeviceProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>();
        Assert.Equal(model, Assert.Single(await profiles.GetModelsOfAsync([dcu.DeviceId])).Value);

        DateTime at = DateTime.UtcNow.AddSeconds(1);
        (await profiles.GetAsync(leaves.Id))!.ApplyGateway(null, at);
        (await profiles.GetAsync(elsewhere.Id))!.ApplyGateway(dcu.DeviceId, at);
        profiles.Remove((await profiles.GetAsync(retires.Id))!);
        DeviceProfile tracked = (await profiles.GetAsync(dcu.Id))!;
        tracked.MoveToModel(moved, null, null);

        IReadOnlyCollection<DeviceProfile> found = await profiles.GetByGatewaysAsync([dcu.DeviceId]);
        Assert.Equal(
            new[] { stays.Id.Value, elsewhere.Id.Value }.Order(), found.Select(p => p.Id.Value).Order());
        Assert.Equal(moved, Assert.Single(await profiles.GetModelsOfAsync([dcu.DeviceId])).Value);

        profiles.Remove(tracked);
        Assert.Empty(await profiles.GetModelsOfAsync([dcu.DeviceId]));
    }

    [Fact]
    public async Task Password_is_stored_protected()
    {
        DeviceModelReference model = await OpenModelAsync(GoldcardDcuStandard.StandardCode, ModelPassword);
        DeviceProfile dcu = await OpenDcuAsync(model, new DevicePassword(OwnPassword));

        AssertProtected(await StoredPasswordAsync("SELECT password FROM dc.device_profile WHERE id = @id;", dcu.Id.Value), OwnPassword);
        AssertProtected(
            await StoredPasswordAsync("SELECT password FROM dc.device_model_profile WHERE device_model_id = @id;", model.Value), ModelPassword);
    }

    private static void AssertProtected(byte[] stored, string password)
        => Assert.False(
            stored.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(password)) >= 0, "The stored column carries the password in clear.");

    private static void AssertKeyMissing(DeviceProfile meter)
    {
        Assert.Equal(DeviceProfileStatus.Pending, meter.Status);
        Assert.Equal(DeviceProfilePendingReason.KeyMissing, meter.PendingReason);
    }

    private async Task<DeviceModelReference> OpenModelAsync(DeviceStandardCode standard, string? password = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var modelId = new DeviceModelReference(Guid.CreateVersion7());
        var model = DeviceModelProfile.Open(modelId, standard);

        if (password is not null)
        {
            model.SetDefaultPassword(new DevicePassword(password));
        }

        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        return modelId;
    }

    private Task<DeviceProfile> OpenDcuAsync(DeviceModelReference model, DevicePassword? password = null, DeviceReference? device = null)
        => OpenAsync(
            device ?? new DeviceReference(Guid.CreateVersion7()),
            model,
            new LogicalDeviceName($"GCED{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}"),
            profile =>
            {
                if (password is not null)
                {
                    profile.SetPassword(password);
                }
            });

    /// <summary>An FID2 meter under the gateway, with an address there and no keys, its own or its model's.</summary>
    private async Task<DeviceProfile> OpenMeterAsync(DeviceReference gateway, LogicalDeviceName? name = null)
        => await OpenAsync(
            new DeviceReference(Guid.CreateVersion7()),
            await OpenModelAsync(Fid2Standard.StandardCode),
            name ?? new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()),
            profile =>
            {
                profile.ApplyGateway(gateway, DateTime.UtcNow);
                profile.SetGatewayAddress(new GatewayNetworkId(0), new GatewayPhysicalAddress(RandomNumberGenerator.GetBytes(12)));
            });

    /// <summary>Opens a profile straight through the repository and answers with it as stored.</summary>
    private async Task<DeviceProfile> OpenAsync(
        DeviceReference device, DeviceModelReference model, LogicalDeviceName? name, Action<DeviceProfile> prepare)
    {
        var profile = DeviceProfile.Open(device, model, name);
        prepare(profile);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        return await commands.LoadAsync(profile.Id.Value);
    }

    private async Task ChangeAsync(DeviceProfileId id, Action<DeviceProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        change((await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(id))!);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task ChangeModelAsync(DeviceModelReference model, Action<DeviceModelProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        change((await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(model))!);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private Task MoveAsync(DeviceProfile dcu, DeviceModelReference model, DateTime at)
        => copy.DeliverAsync("dm.device.updated.v1", new DeviceUpdatedIntegrationEvent(
            Guid.CreateVersion7(), at, dcu.DeviceId.Value, dcu.LogicalDeviceName!.Value, model.Value));

    private async Task<DevicePassword?> EffectivePasswordAsync(DeviceProfileId id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceProfile profile = (await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(id))!;

        return profile.EffectivePassword(
            await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().GetByModelAsync(profile.DeviceModelId!));
    }

    private async Task<byte[]> StoredPasswordAsync(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // The two statements above, no input.
        command.CommandText = sql;
#pragma warning restore CA2100
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = id;
        command.Parameters.Add(parameter);

        return Assert.IsType<byte[]>(await command.ExecuteScalarAsync());
    }
}
