using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Add;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.ChangeVersion;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Clear;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetHeader;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Remove;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A firmware version's object list read and edited by hand through <see cref="ISerginDispatcher"/>: create, add, remove,
/// change a version, clear and delete, the header's counts of the devices that expect the version, the right each command needs,
/// and that a list whose firmware copy is removed is absent for every reader.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class FirmwareObjectListCommandTests(SerginWebApiFactory<Program> factory)
{
    private const string Clock = "0-0:1.0.0.255";

    [Fact]
    public async Task Create_makes_an_empty_manual_list()
    {
        Guid firmware = await FirmwareAsync();

        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(firmware);

        Assert.False(created.IsError, Describe(created));
        Versioned<FirmwareObjectListResponse> list = await LoadAsync(firmware);
        Assert.Equal(FirmwareObjectListSource.Manual, list.Value.Source);
        Assert.Empty(list.Value.Objects);
        Assert.Null(list.Value.PromotedFromProfileId);
        Assert.Equal(firmware, list.Value.Id);
        FirmwareObjectListHeader header = await HeaderAsync(firmware);
        Assert.True(header.HasList);
    }

    [Fact]
    public async Task Create_twice_is_refused()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0));

        ErrorOr<CreateFirmwareObjectListCommandResponse> again = await CreateAsync(firmware);

        Assert.Equal(ErrorType.Conflict, again.FirstError.Type);
        Assert.Single((await LoadAsync(firmware)).Value.Objects);
    }

    [Fact]
    public async Task From_standard_takes_every_object_of_the_models_standard()
    {
        Guid firmware = await StandardFirmwareAsync(GoldcardDcuStandard.StandardCode, "gateway");
        Assert.Equal(FirmwareStandardSeed.GoldcardDcuRows(factory.Services).Count, (await HeaderAsync(firmware)).StandardObjectCount);

        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await FromStandardAsync(firmware);

        Assert.False(created.IsError, Describe(created));
        Versioned<FirmwareObjectListResponse> list = await LoadAsync(firmware);
        Assert.Equal(FirmwareObjectListSource.Manual, list.Value.Source);
        Assert.NotEmpty(list.Value.Objects);
        Assert.Equal(
            FirmwareStandardSeed.GoldcardDcuRows(factory.Services).OrderBy(row => row.ClassId).ThenBy(row => row.Obis, StringComparer.Ordinal),
            list.Value.Objects);

        ErrorOr<CreateFirmwareObjectListCommandResponse> again = await FromStandardAsync(firmware);
        Assert.Equal("FirmwareObjectList.ListExists", again.FirstError.Code);
    }

    [Fact]
    public async Task From_standard_is_refused_for_a_standard_that_lists_nothing()
    {
        Guid generic = await StandardFirmwareAsync(DeviceStandardCode.Generic, "gateway");

        // No model profile yet is Generic too.
        foreach (Guid firmware in new[] { generic, await FirmwareAsync() })
        {
            ErrorOr<CreateFirmwareObjectListCommandResponse> refused = await FromStandardAsync(firmware);

            Assert.Equal(ErrorType.Validation, refused.FirstError.Type);
            Assert.Equal("The model's device standard lists no objects.", refused.FirstError.Description);
            Assert.Equal((false, 0), ((await HeaderAsync(firmware)).HasList, (await HeaderAsync(firmware)).StandardObjectCount));
        }
    }

    [Fact]
    public async Task From_standard_and_from_a_device_is_refused()
    {
        Guid firmware = await StandardFirmwareAsync(GoldcardDcuStandard.StandardCode, "gateway");
        Device device = await DiscoveredDeviceAsync(firmware, ObjectListCases.Clock);

        ErrorOr<CreateFirmwareObjectListCommandResponse> refused = await FromStandardAsync(firmware, new DeviceProfileId(device.Profile));

        Assert.Equal("Take the objects from a device or from the standard, not from both.", refused.FirstError.Description);
        Assert.False((await HeaderAsync(firmware)).HasList);
    }

    [Fact]
    public async Task Add_stores_and_sets_manual()
    {
        Guid firmware = await FirmwareAsync();
        await InsertAsync(FirmwareObjectList.Promote(
            Ref(firmware),
            new PromotedFrom(new DeviceProfileId(Guid.CreateVersion7()), "device-1", DateTime.UtcNow),
            [ObjectListCases.Clock, ObjectListCases.Energy]));
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(firmware);
        Assert.Equal(FirmwareObjectListSource.Promoted, before.Value.Source);
        Assert.Equal("device-1", before.Value.PromotedFromDeviceText);

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> added = await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 1, "0-0:96.1.0.255", 2));

        Assert.False(added.IsError, Describe(added));
        Versioned<FirmwareObjectListResponse> after = await LoadAsync(firmware);
        Assert.Equal(FirmwareObjectListSource.Manual, after.Value.Source);
        Assert.Null(after.Value.PromotedFromProfileId);
        Assert.Null(after.Value.PromotedFromDeviceText);
        Assert.Null(after.Value.PromotedReadAtUtc);
        Assert.Equal(
            [new CosemObjectRow(1, "0-0:96.1.0.255", 2), ObjectListCases.Energy, ObjectListCases.Clock],
            [.. after.Value.Objects]);
        Assert.NotEqual(before.Version, after.Version);
    }

    [Fact]
    public async Task Add_bounds()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);

        foreach ((int classId, string obis, int version, string property) in new (int, string, int, string)[]
        {
            (-1, Clock, 0, "ClassId"),
            (65536, Clock, 0, "ClassId"),
            (8, Clock, -1, "Version"),
            (8, Clock, 256, "Version"),
            (8, "1-0:1.8.0", 0, "Obis"),
            (8, "1-0:1.8.0.256", 0, "Obis"),
            (8, "abc", 0, "Obis"),
        })
        {
            ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> refused =
                await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), classId, obis, version));

            Assert.True(refused.IsError, $"{classId} {obis} {version} was accepted.");
            Assert.Equal(ErrorType.Validation, refused.FirstError.Type);
            Assert.Equal(property, refused.FirstError.Code);
        }

        Assert.Empty((await LoadAsync(firmware)).Value.Objects);

        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 0, "0-0:0.0.0.0", 0))).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 65535, "255-255:255.255.255.255", 255))).IsError);
        Assert.Equal(2, (await LoadAsync(firmware)).Value.Objects.Count);
    }

    [Fact]
    public async Task Add_BadClassBadObisBadVersion_ReturnsThreeFieldErrors()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> refused =
            await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 70000, "bad", 300));

        Assert.All(refused.Errors, error => Assert.Equal(ErrorType.Validation, error.Type));
        Assert.Equal(["ClassId", "Obis", "Version"], refused.Errors.Select(error => error.Code).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Add_BadObisOnMissingList_ReturnsOnlyObisError()
    {
        var unknownFirmware = Guid.CreateVersion7();

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> refused =
            await SendAsync(unknownFirmware, new AddFirmwareObjectCommand(Ref(unknownFirmware), 8, "bad", 0));

        Assert.Equal("Obis", Assert.Single(refused.Errors).Code);
    }

    [Fact]
    public async Task Obis_spellings_are_one_object()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);

        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 3, "01-0:1.8.0.255", 0))).IsError);
        Assert.Equal(new CosemObjectRow(3, "1-0:1.8.0.255", 0), Assert.Single((await LoadAsync(firmware)).Value.Objects));

        foreach (string spelling in new[] { "1.0.1.8.0.255", "1-0:1.8.0*255", "1-0:1.8.0.255" })
        {
            ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> again =
                await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 3, spelling, 1));
            Assert.Equal(ErrorType.Conflict, again.FirstError.Type);
        }

        ErrorOr<Versioned<ChangeFirmwareObjectVersionCommandResponse>> changed =
            await SendAsync(firmware, new ChangeFirmwareObjectVersionCommand(Ref(firmware), 3, "1.0.1.8.0.255", 4));
        Assert.False(changed.IsError, Describe(changed));
        Assert.Equal(new CosemObjectRow(3, "1-0:1.8.0.255", 4), Assert.Single((await LoadAsync(firmware)).Value.Objects));

        ErrorOr<Versioned<RemoveFirmwareObjectCommandResponse>> removed =
            await SendAsync(firmware, new RemoveFirmwareObjectCommand(Ref(firmware), 3, "01-0:1.8.0*255"));
        Assert.False(removed.IsError, Describe(removed));
        Assert.Empty((await LoadAsync(firmware)).Value.Objects);
    }

    [Fact]
    public async Task Add_duplicate_is_refused()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> again =
            await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 1));

        Assert.Equal(ErrorType.Conflict, again.FirstError.Type);
        Assert.Equal(new CosemObjectRow(8, Clock, 0), Assert.Single((await LoadAsync(firmware)).Value.Objects));
    }

    [Fact]
    public async Task Remove_and_change_version_of_an_absent_object_are_refused()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);

        ErrorOr<Versioned<RemoveFirmwareObjectCommandResponse>> removed =
            await SendAsync(firmware, new RemoveFirmwareObjectCommand(Ref(firmware), 3, Clock));
        ErrorOr<Versioned<ChangeFirmwareObjectVersionCommandResponse>> changed =
            await SendAsync(firmware, new ChangeFirmwareObjectVersionCommand(Ref(firmware), 3, Clock, 1));

        Assert.Equal(ErrorType.NotFound, removed.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, changed.FirstError.Type);
        Assert.Equal(new CosemObjectRow(8, Clock, 0), Assert.Single((await LoadAsync(firmware)).Value.Objects));
    }

    [Fact]
    public async Task Commands_on_a_firmware_without_a_list_are_not_found()
    {
        Guid firmware = await FirmwareAsync();
        var version = RowVersion.Create();

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> added = await Dispatch(d =>
            d.SendVersionedAsync(new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0), version));
        ErrorOr<Versioned<FirmwareObjectListResponse>> read = await Dispatch(d =>
            d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(Ref(firmware))));

        Assert.Equal(ErrorType.NotFound, added.FirstError.Type);
        Assert.Equal(ErrorType.NotFound, read.FirstError.Type);
    }

    [Fact]
    public async Task Replace_with_the_same_objects_keeps_keys_and_moves_versions()
    {
        Guid firmware = await FirmwareAsync();
        PromotedFrom source = new(new DeviceProfileId(Guid.CreateVersion7()), "device-1", DateTime.UtcNow);
        await InsertAsync(FirmwareObjectList.Promote(Ref(firmware), source, [ObjectListCases.Clock, ObjectListCases.Energy]));

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            IFirmwareObjectListRepository repository = scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>();
            FirmwareObjectList list = (await repository.GetAsync(Ref(firmware)))!;
            list.ReplaceWith(source with { DeviceText = "device-2" }, [ObjectListCases.Clock with { Version = 1 }, ObjectListCases.Energy, new CosemObjectRow(1, "0-0:96.1.0.255", 0)]);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        Versioned<FirmwareObjectListResponse> after = await LoadAsync(firmware);
        Assert.Equal("device-2", after.Value.PromotedFromDeviceText);
        Assert.Equal(
            [new CosemObjectRow(1, "0-0:96.1.0.255", 0), ObjectListCases.Energy, ObjectListCases.Clock with { Version = 1 }],
            [.. after.Value.Objects]);

        using IServiceScope again = factory.Services.CreateScope();
        FirmwareObjectList reread = (await again.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>().GetAsync(Ref(firmware)))!;
        reread.ReplaceWith(source, [ObjectListCases.Energy]);
        await again.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        Assert.Equal(ObjectListCases.Energy, Assert.Single((await LoadAsync(firmware)).Value.Objects));
    }

    [Fact]
    public async Task Clear_keeps_an_empty_list()
    {
        Guid firmware = await FirmwareAsync();
        Device device = await DiscoveredDeviceAsync(firmware, ObjectListCases.Clock);
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);
        Assert.Equal(ObjectListState.Matches, await StateAsync(device));

        ErrorOr<Versioned<ClearFirmwareObjectListCommandResponse>> cleared = await SendAsync(firmware, new ClearFirmwareObjectListCommand(Ref(firmware)));

        Assert.False(cleared.IsError, Describe(cleared));
        Versioned<FirmwareObjectListResponse> list = await LoadAsync(firmware);
        Assert.Empty(list.Value.Objects);
        Assert.Equal(FirmwareObjectListSource.Manual, list.Value.Source);
        Assert.Equal(ObjectListState.Differs, await StateAsync(device));
    }

    [Fact]
    public async Task Delete_leaves_none()
    {
        Guid firmware = await FirmwareAsync();
        Device device = await DiscoveredDeviceAsync(firmware, ObjectListCases.Clock);
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);
        Assert.Equal(ObjectListState.Matches, await StateAsync(device));
        await SendAsync(firmware, new ClearFirmwareObjectListCommand(Ref(firmware)));
        Assert.Equal(ObjectListState.Differs, await StateAsync(device));

        ErrorOr<Versioned<DeleteFirmwareObjectListCommandResponse>> deleted = await SendAsync(firmware, new DeleteFirmwareObjectListCommand(Ref(firmware)));

        Assert.False(deleted.IsError, Describe(deleted));
        Assert.Equal(ErrorType.NotFound, (await Dispatch(d => d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(Ref(firmware))))).FirstError.Type);
        Assert.Equal(ObjectListState.NoFirmwareList, await StateAsync(device));
        Assert.False((await HeaderAsync(firmware)).HasList);
        Assert.Equal(ErrorType.NotFound, (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(Ref(firmware))))).FirstError.Type);
    }

    [Fact]
    public async Task List_can_be_created_again_after_delete()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new DeleteFirmwareObjectListCommand(Ref(firmware)))).IsError);

        ErrorOr<CreateFirmwareObjectListCommandResponse> again = await CreateAsync(firmware);

        Assert.False(again.IsError, Describe(again));
        Assert.Empty((await LoadAsync(firmware)).Value.Objects);
    }

    [Fact]
    public async Task Stale_version_is_refused()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        RowVersion stale = (await LoadAsync(firmware)).Version;
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);

        ErrorOr<Versioned<AddFirmwareObjectCommandResponse>> refused = await Dispatch(d =>
            d.SendVersionedAsync(new AddFirmwareObjectCommand(Ref(firmware), 3, "1-0:1.8.0.255", 0), stale));

        Assert.True(refused.IsError);
        Assert.True(VersionErrors.IsStale(refused.FirstError));
        Assert.Single((await LoadAsync(firmware)).Value.Objects);
    }

    [Fact]
    public async Task Without_update_right_is_forbidden()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller reader = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, DeviceModelProfilePermissions.Read.Permission);
        FirmwareVersionReference id = Ref(firmware);

        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new CreateFirmwareObjectListCommand(Ref(await FirmwareAsync()), null), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new AddFirmwareObjectCommand(id, 8, Clock, 0), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new RemoveFirmwareObjectCommand(id, 8, Clock), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new ChangeFirmwareObjectVersionCommand(id, 8, Clock, 1), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new ClearFirmwareObjectListCommand(id), reader)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new DeleteFirmwareObjectListCommand(id), reader)).FirstError.Type);
        Assert.Empty((await LoadAsync(firmware)).Value.Objects);

        // Reading takes the model profiles' right, not the list's.
        TestCaller updater = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, FirmwareObjectListPermissions.Update.Permission);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new GetFirmwareObjectListQueryCommand(id), updater)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new GetFirmwareObjectListAuditQueryCommand(id), updater)).FirstError.Type);
        Assert.Equal(ErrorType.Forbidden, (await tree.TrySendAsync(new GetFirmwareObjectListHeaderQueryCommand(firmware), updater)).FirstError.Type);
        Assert.False((await tree.TrySendAsync(new GetFirmwareObjectListHeaderQueryCommand(firmware), reader)).IsError);
        Assert.False((await tree.TrySendAsync(new GetFirmwareObjectListAuditQueryCommand(id), reader)).IsError);
    }

    [Fact]
    public async Task Removed_firmware_is_not_found_and_refuses_every_command()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);
        RowVersion version = (await LoadAsync(firmware)).Version;
        await ExecuteAsync("UPDATE dc.firmware_version SET removed_at_utc = now() WHERE firmware_version_id = @firmware;", new { firmware });
        FirmwareVersionReference id = Ref(firmware);

        Assert.Equal(ErrorType.NotFound, (await Dispatch(d => d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(id)))).FirstError.Type);
        Assert.Equal(ErrorType.NotFound, (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(id)))).FirstError.Type);
        Assert.Equal(ErrorType.NotFound, (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListHeaderQueryCommand(firmware)))).FirstError.Type);

        Assert.True((await CreateAsync(firmware)).IsError);
        Assert.True((await Dispatch(d => d.SendVersionedAsync(new AddFirmwareObjectCommand(id, 3, "1-0:1.8.0.255", 0), version))).IsError);
        Assert.True((await Dispatch(d => d.SendVersionedAsync(new RemoveFirmwareObjectCommand(id, 8, Clock), version))).IsError);
        Assert.True((await Dispatch(d => d.SendVersionedAsync(new ChangeFirmwareObjectVersionCommand(id, 8, Clock, 1), version))).IsError);
        Assert.True((await Dispatch(d => d.SendVersionedAsync(new ClearFirmwareObjectListCommand(id), version))).IsError);
        Assert.True((await Dispatch(d => d.SendVersionedAsync(new DeleteFirmwareObjectListCommand(id), version))).IsError);
        Assert.Equal(1, await CountAsync("SELECT count(*)::int FROM dc.firmware_cosem_object WHERE firmware_version_id = @firmware", firmware));
    }

    [Fact]
    public async Task Header_counts_expecting_and_differing()
    {
        Guid firmware = await FirmwareAsync();
        Guid other = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0))).IsError);
        Device matches = await DiscoveredDeviceAsync(firmware, ObjectListCases.Clock);
        await DiscoveredDeviceAsync(firmware, ObjectListCases.Energy);
        await DiscoveredDeviceAsync(firmware);
        await DiscoveredDeviceAsync(other, ObjectListCases.Energy);
        Device deleted = await DiscoveredDeviceAsync(firmware, ObjectListCases.Energy);
        await ExecuteAsync("UPDATE dc.device_profile SET deleted_at_utc = now(), deleted_by = gen_random_uuid() WHERE id = @profile;", new { profile = deleted.Profile });

        FirmwareObjectListHeader header = await HeaderAsync(firmware);

        Assert.Equal(firmware, header.FirmwareVersionId);
        Assert.Equal("1.0.0", header.Version);
        Assert.True(header.HasList);
        Assert.Equal(3, header.DevicesExpecting);
        Assert.Equal(1, header.DevicesDiffering);
        Assert.Equal(ObjectListState.Matches, await StateAsync(matches));
        FirmwareObjectListHeader none = await HeaderAsync(other);
        Assert.False(none.HasList);
        Assert.Equal(1, none.DevicesExpecting);
        Assert.Equal(0, none.DevicesDiffering);
    }

    [Fact]
    public async Task Changed_at_follows_an_edit_of_the_objects()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        DateTime created = (await LoadAsync(firmware)).Value.ChangedAtUtc;

        await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 8, Clock, 0));

        Assert.True((await LoadAsync(firmware)).Value.ChangedAtUtc > created);
    }

    [Fact]
    public async Task Every_edit_of_a_manual_list_stamps_who_and_when_and_raises_the_version_once()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        FirmwareVersionReference id = Ref(firmware);

        await AssertEditAsync(firmware, new AddFirmwareObjectCommand(id, 8, Clock, 0));
        await AssertEditAsync(firmware, new ChangeFirmwareObjectVersionCommand(id, 8, Clock, 1));
        await AssertEditAsync(firmware, new RemoveFirmwareObjectCommand(id, 8, Clock));
        await AssertEditAsync(firmware, new AddFirmwareObjectCommand(id, 3, "1-0:1.8.0.255", 0));
        await AssertEditAsync(firmware, new ClearFirmwareObjectListCommand(id));
    }

    [Fact]
    public async Task A_refused_edit_leaves_the_stamp_and_the_version()
    {
        Guid firmware = await FirmwareAsync();
        Assert.False((await CreateAsync(firmware)).IsError);
        FirmwareVersionReference id = Ref(firmware);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(id, 8, Clock, 0))).IsError);
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(firmware);
        AuditInfo stamp = (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(id)))).Value;

        Assert.True((await SendAsync(firmware, new AddFirmwareObjectCommand(id, 8, Clock, 5))).IsError);
        Assert.True((await SendAsync(firmware, new RemoveFirmwareObjectCommand(id, 3, Clock))).IsError);
        Assert.True((await SendAsync(firmware, new ChangeFirmwareObjectVersionCommand(id, 3, Clock, 1))).IsError);

        Versioned<FirmwareObjectListResponse> after = await LoadAsync(firmware);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.Value.ChangedAtUtc, after.Value.ChangedAtUtc);
        Assert.Equal(stamp, (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(id)))).Value);
    }

    // One edit (the revision counts the saved edits): the list's own modified stamp is the acting user's and moves, ChangedAtUtc follows it, the row version rises once.
    private async Task AssertEditAsync<TResponse>(Guid firmware, MediatR.IRequest<ErrorOr<TResponse>> command)
    {
        FirmwareVersionReference id = Ref(firmware);
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(firmware);
        AuditInfo stampBefore = (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(id)))).Value;
        long versionsBefore = await RevisionAsync(firmware);

        ErrorOr<Versioned<TResponse>> sent = await SendAsync(firmware, command);

        Assert.False(sent.IsError, Describe(sent));
        Versioned<FirmwareObjectListResponse> after = await LoadAsync(firmware);
        AuditInfo stamp = (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(id)))).Value;
        Assert.NotNull(stamp.ModifiedAtUtc);
        Assert.Equal(stamp.CreatedBy, stamp.ModifiedBy);
        Assert.Equal(stamp.ModifiedAtUtc, after.Value.ChangedAtUtc);
        Assert.True(stampBefore.ModifiedAtUtc is null || stamp.ModifiedAtUtc > stampBefore.ModifiedAtUtc);
        Assert.True(after.Value.ChangedAtUtc > before.Value.ChangedAtUtc);
        Assert.NotEqual(before.Version, after.Version);
        Assert.Equal(versionsBefore + 1, await RevisionAsync(firmware));
    }

    [Fact]
    public async Task Audit_stamps_the_list()
    {
        Guid firmware = await FirmwareAsync();
        await InsertAsync(FirmwareObjectList.Promote(
            Ref(firmware), new PromotedFrom(new DeviceProfileId(Guid.CreateVersion7()), "device-1", DateTime.UtcNow), [ObjectListCases.Clock]));

        ErrorOr<AuditInfo> audit = await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(Ref(firmware))));

        Assert.False(audit.IsError, Describe(audit));
        Assert.Null(audit.Value.ModifiedAtUtc);
        Assert.False((await SendAsync(firmware, new AddFirmwareObjectCommand(Ref(firmware), 3, "1-0:1.8.0.255", 0))).IsError);
        Assert.NotNull((await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(Ref(firmware))))).Value.ModifiedAtUtc);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------

    private sealed record Device(Guid Id, Guid Profile);

    private static FirmwareVersionReference Ref(Guid firmware) => new(firmware);

    private static string Describe<T>(ErrorOr<T> result) => result.IsError ? $"{result.FirstError.Code}: {result.FirstError.Description}" : string.Empty;

    private async Task<T> Dispatch<T>(Func<ISerginDispatcher, Task<T>> send)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await send(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
    }

    private Task<ErrorOr<CreateFirmwareObjectListCommandResponse>> FromStandardAsync(Guid firmware, DeviceProfileId? device = null) =>
        Dispatch(dispatcher => dispatcher.SendAsync(new CreateFirmwareObjectListCommand(Ref(firmware), device, FromStandard: true)));

    /// <summary>A live firmware copy of a model of <paramref name="kind"/> whose profile uses <paramref name="standard"/>.</summary>
    private async Task<Guid> StandardFirmwareAsync(DeviceStandardCode standard, string kind)
    {
        Guid firmware = await FirmwareAsync();
        await FirmwareStandardSeed.UseStandardAsync(factory.Services, firmware, standard, kind);

        return firmware;
    }

    private Task<ErrorOr<CreateFirmwareObjectListCommandResponse>> CreateAsync(Guid firmware) =>
        Dispatch(d => d.SendAsync(new CreateFirmwareObjectListCommand(Ref(firmware), null)));

    /// <summary>Sends a guarded command at the list's current version, as its page would hold it.</summary>
    private async Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(Guid firmware, MediatR.IRequest<ErrorOr<TResponse>> command)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<FirmwareObjectListResponse>> loaded = await dispatcher.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(Ref(firmware)));

        return await dispatcher.SendVersionedAsync(command, loaded.IsError ? RowVersion.Create() : loaded.Value.Version);
    }

    private async Task<Versioned<FirmwareObjectListResponse>> LoadAsync(Guid firmware)
    {
        ErrorOr<Versioned<FirmwareObjectListResponse>> loaded = await Dispatch(d => d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(Ref(firmware))));
        Assert.False(loaded.IsError, Describe(loaded));

        return loaded.Value;
    }

    private async Task<FirmwareObjectListHeader> HeaderAsync(Guid firmware)
    {
        ErrorOr<FirmwareObjectListHeader> header = await Dispatch(d => d.SendAsync(new GetFirmwareObjectListHeaderQueryCommand(firmware)));
        Assert.False(header.IsError, Describe(header));

        return header.Value;
    }

    // From the repository: these profiles are written straight to dc, and the query finds none without a device in DeviceManagement.
    private async Task<ObjectListState> StateAsync(Device device)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        Versioned<DeviceProfileQueryResponse>? detail = await scope.ServiceProvider.GetRequiredService<IGetDeviceProfileQueryRepository>()
            .GetDeviceProfileById(new DeviceProfileId(device.Profile));
        Assert.NotNull(detail);

        return detail.Value.ObjectListState;
    }

    /// <summary>A live firmware copy on a model of its own, written straight to <c>dc</c>.</summary>
    private async Task<Guid> FirmwareAsync()
    {
        var firmware = Guid.CreateVersion7();
        await ExecuteAsync(
            "INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc) VALUES (@firmware, @model, '1.0.0', now());",
            new { firmware, model = Guid.CreateVersion7() });

        return firmware;
    }

    private async Task InsertAsync(FirmwareObjectList list)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IFirmwareObjectListRepository>().Insert(list);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    /// <summary>A device profile expecting <paramref name="firmware"/>, with the rows its meter listed (none: never discovered).</summary>
    private async Task<Device> DiscoveredDeviceAsync(Guid firmware, params CosemObjectRow[] rows)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var device = new DeviceReference(Guid.CreateVersion7());
        var profile = DeviceProfile.Open(
            device, deviceModelId: null, new LogicalDeviceName(DeviceProfileCommandTests.UniqueFid2Name()), Ref(firmware), DateTime.UtcNow);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        if (rows.Length > 0)
        {
            await ExecuteAsync(
                "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), @count);",
                new { profile = profile.Id.Value, count = rows.Length });

            foreach (CosemObjectRow row in rows)
            {
                await ExecuteAsync(
                    """
                    INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                    VALUES (@profile, @classId, @version, @obis, '[]'::jsonb, '[]'::jsonb, now());
                    """,
                    new { profile = profile.Id.Value, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis });
            }
        }

        return new Device(device.Value, profile.Id.Value);
    }

    private async Task<long> RevisionAsync(Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.ExecuteScalarAsync<long>(
            connection, "SELECT revision FROM dc.firmware_object_list WHERE firmware_version_id = @firmware", new { firmware });
    }

    private async Task<int> CountAsync(string sql, Guid firmware)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        return await Dapper.SqlMapper.ExecuteScalarAsync<int>(connection, sql, new { firmware });
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }
}
