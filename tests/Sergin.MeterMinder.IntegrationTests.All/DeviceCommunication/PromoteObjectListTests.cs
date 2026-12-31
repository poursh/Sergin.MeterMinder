using System.Data.Common;
using ErrorOr;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.FirmwareObjectLists.Commands.Promote;
using Sergin.MeterMinder.DeviceCommunication.Application.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// A device's discovered objects becoming its firmware's list, by <see cref="PromoteCosemObjectListCommand"/> or by
/// <see cref="CreateFirmwareObjectListCommand"/> with a device: what is stored, every reason to refuse (in
/// <see cref="PromoteRule"/>'s order), the device's scope, and that the COSEM page's query answers the same state as the list.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class PromoteObjectListTests(SerginWebApiFactory<Program> factory)
{
    private const string Expected = "1.0.0";

    private static readonly DateTime readAt = new(2026, 12, 20, 10, 30, 0, DateTimeKind.Utc);

    private static readonly CosemObjectRow serial = new(1, "0-0:96.1.0.255", 0);

    private static readonly CosemObjectRow[] oldRows = [ObjectListCases.Clock, new(1, "0-0:96.1.1.255", 0), new(70, "0-0:96.3.10.255", 0)];

    private static readonly CosemObjectRow[] deviceRows = [ObjectListCases.Clock with { Version = 1 }, ObjectListCases.Energy];

    private readonly CosemCommandValidationTests profiles = new(factory);

    // Each case breaks every later condition too, so the order shows.
    [Theory]
    [InlineData(null, null, false, null, PromoteBlock.NoExpectedFirmware)]
    [InlineData(Expected, null, false, null, PromoteBlock.FirmwareNotReported)]
    [InlineData(Expected, "2.0.0", false, null, PromoteBlock.FirmwareDiffers)]
    [InlineData(Expected, Expected, false, null, PromoteBlock.NotDiscovered)]
    [InlineData(Expected, Expected, true, null, PromoteBlock.DiscoveredUnderOther)]
    [InlineData(Expected, Expected, true, "0.9.0", PromoteBlock.DiscoveredUnderOther)]
    [InlineData(Expected, Expected, true, Expected, PromoteBlock.None)]
    [InlineData("1.0.0  ", Expected, true, Expected, PromoteBlock.None)]
    public void Rule_order(string? expected, string? reported, bool discovered, string? readUnder, PromoteBlock block) =>
        Assert.Equal(block, PromoteRule.Evaluate(expected, reported, discovered ? readAt : null, readUnder));

    [Fact]
    public async Task Promote_replaces_the_whole_list()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows });
        Assert.Equal(ObjectListState.Differs, await StateAsync(meter));

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(meter);

        Assert.False(promoted.IsError, Describe(promoted));
        FirmwareObjectListResponse list = (await LoadAsync(meter)).Value;
        Assert.Equal([ObjectListCases.Energy, ObjectListCases.Clock with { Version = 1 }], [.. list.Objects]);
        AssertPromotedFrom(meter, list);
        Assert.Equal(ObjectListState.Matches, await StateAsync(meter));
        AuditInfo stamp = (await Dispatch(d => d.SendAsync(new GetFirmwareObjectListAuditQueryCommand(meter.Ref)))).Value;
        Assert.NotNull(stamp.ModifiedAtUtc);
        Assert.NotNull(stamp.ModifiedBy);
    }

    [Fact]
    public async Task Create_from_device_makes_a_promoted_list()
    {
        Meter meter = await MeterAsync(new() { Device = deviceRows });

        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(meter);

        Assert.False(created.IsError, Describe(created));
        FirmwareObjectListResponse list = (await LoadAsync(meter)).Value;
        Assert.Equal([ObjectListCases.Energy, ObjectListCases.Clock with { Version = 1 }], [.. list.Objects]);
        AssertPromotedFrom(meter, list);
        Assert.Equal(ObjectListState.Matches, await StateAsync(meter));
    }

    [Theory]
    [InlineData(PromoteBlock.NoExpectedFirmware)]
    [InlineData(PromoteBlock.FirmwareNotReported)]
    [InlineData(PromoteBlock.FirmwareDiffers)]
    [InlineData(PromoteBlock.NotDiscovered)]
    [InlineData(PromoteBlock.DiscoveredUnderOther)]
    public async Task Promote_refused(PromoteBlock block)
    {
        Setup setup = new() { Firmware = oldRows, Device = deviceRows };
        Setup blocked = block switch
        {
            PromoteBlock.NoExpectedFirmware => setup with { Expects = false },
            PromoteBlock.FirmwareNotReported => setup with { Reported = null },
            PromoteBlock.FirmwareDiffers => setup with { Reported = "2.0.0", ReadUnder = "2.0.0" },
            PromoteBlock.NotDiscovered => setup with { Device = null },
            PromoteBlock.DiscoveredUnderOther => setup with { ReadUnder = "0.9.0" },
            _ => throw new ArgumentOutOfRangeException(nameof(block)),
        };
        Meter meter = await MeterAsync(blocked);
        Meter without = await MeterAsync(blocked with { Firmware = null });
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(meter);
        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(without);

        AssertRefused(promoted.ErrorsOrEmptyList, block.ToString());
        AssertRefused(created.ErrorsOrEmptyList, block.ToString());
        Assert.Equal(block, (await QueryAsync(meter)).Firmware.PromoteBlock);
        await AssertUnchangedAsync(meter, before);
        await AssertNoListAsync(without);

        if (block == PromoteBlock.FirmwareDiffers)
        {
            Assert.Contains("2.0.0", promoted.FirstError.Description, StringComparison.Ordinal);
            Assert.Contains(Expected, promoted.FirstError.Description, StringComparison.Ordinal);
        }
    }

    // The meter was discovered on a connection whose firmware read failed, so nobody knows which firmware listed the rows.
    [Fact]
    public async Task Null_stamp_is_refused()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows, ReadUnder = null });
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(meter);

        AssertRefused(promoted.ErrorsOrEmptyList, nameof(PromoteBlock.DiscoveredUnderOther));
        await AssertUnchangedAsync(meter, before);
    }

    [Fact]
    public async Task Promote_for_a_firmware_the_device_does_not_expect_is_refused()
    {
        // The same version text on another model's firmware: only the id tells them apart.
        Meter target = await MeterAsync(new() { Firmware = oldRows });
        Meter unlisted = await MeterAsync(new());
        Meter meter = await MeterAsync(new() { Device = deviceRows });
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(target);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(target with { Profile = meter.Profile });
        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(unlisted with { Profile = meter.Profile });

        AssertRefused(promoted.ErrorsOrEmptyList, "FirmwareNotExpected");
        AssertRefused(created.ErrorsOrEmptyList, "FirmwareNotExpected");
        await AssertUnchangedAsync(target, before);
        await AssertNoListAsync(unlisted);
    }

    [Fact]
    public async Task Removed_firmware_is_refused()
    {
        Meter meter = await MeterAsync(new() { Device = deviceRows });
        await ExecuteAsync("UPDATE dc.firmware_version SET removed_at_utc = now() WHERE firmware_version_id = @id;", new { id = meter.FirmwareId });

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await Dispatch(d =>
            d.SendVersionedAsync(new PromoteCosemObjectListCommand(meter.Ref, meter.ProfileId), RowVersion.Create()));
        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(meter);

        Assert.True(promoted.IsError);
        AssertRefused(created.ErrorsOrEmptyList, nameof(CreateFirmwareObjectListCommand.FirmwareVersionId));
        FirmwareComparisonView firmware = (await QueryAsync(meter)).Firmware;
        Assert.Null(firmware.FirmwareVersionId);
        Assert.Null(firmware.Version);
        Assert.Equal(PromoteBlock.NoExpectedFirmware, firmware.PromoteBlock);
    }

    [Fact]
    public async Task Promote_without_a_list_is_not_found()
    {
        Meter meter = await MeterAsync(new() { Device = deviceRows });

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await Dispatch(d =>
            d.SendVersionedAsync(new PromoteCosemObjectListCommand(meter.Ref, meter.ProfileId), RowVersion.Create()));

        Assert.Equal(ErrorType.NotFound, promoted.FirstError.Type);
        await AssertNoListAsync(meter);
    }

    [Fact]
    public async Task Stale_list_version_is_refused_and_keeps_the_list()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows });
        RowVersion stale = (await LoadAsync(meter)).Version;
        Assert.False((await PromoteAsync(meter)).IsError);
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);
        await ExecuteAsync("DELETE FROM dc.cosem_object WHERE device_profile_id = @id;", new { id = meter.Profile });

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> refused = await Dispatch(d =>
            d.SendVersionedAsync(new PromoteCosemObjectListCommand(meter.Ref, meter.ProfileId), stale));

        Assert.True(refused.IsError);
        Assert.True(VersionErrors.IsStale(refused.FirstError));
        await AssertUnchangedAsync(meter, before);
    }

    [Fact]
    public async Task Create_from_device_when_a_list_exists_is_refused()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows });
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);

        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(meter);

        Assert.Equal(ErrorType.Conflict, created.FirstError.Type);
        await AssertUnchangedAsync(meter, before);
    }

    [Fact]
    public async Task Device_out_of_reach_reads_as_missing()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows, Scope = tree.South });
        Meter inReach = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows, Scope = tree.Feeder1 });
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, FirmwareObjectListPermissions.Update.Permission);
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> refused = await PromoteAsync(meter, caller, tree.North);
        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> missing =
            await PromoteAsync(meter with { Profile = Guid.CreateVersion7() }, caller, tree.North);
        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> reached = await PromoteAsync(inReach, caller, tree.North);

        AssertRefused(refused.ErrorsOrEmptyList, nameof(PromoteCosemObjectListCommand.DeviceProfileId));
        Assert.Equal(Assert.Single(missing.Errors).Description, refused.FirstError.Description);
        await AssertUnchangedAsync(meter, before);
        Assert.False(reached.IsError, Describe(reached));
    }

    [Fact]
    public async Task Devices_read_only_on_another_scope_is_refused()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows, Scope = tree.Feeder1 });
        Meter without = await MeterAsync(new() { Device = deviceRows, Scope = tree.Feeder1 });
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, FirmwareObjectListPermissions.Update.Permission);
        Guid elsewhere = await tree.CreateRoleAsync(
            tree.South, $"read-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.Read.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, elsewhere, tree.South, includeSubtree: true)).IsError);
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(meter);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(meter, caller, tree.North);
        ErrorOr<CreateFirmwareObjectListCommandResponse> created = await CreateAsync(without, caller, tree.North);

        AssertRefused(promoted.ErrorsOrEmptyList, DeviceProfileErrorCodes.NotPermittedOnScope);
        AssertRefused(created.ErrorsOrEmptyList, DeviceProfileErrorCodes.NotPermittedOnScope);
        await AssertUnchangedAsync(meter, before);
        await AssertNoListAsync(without);
    }

    [Fact]
    public async Task Without_update_right_is_forbidden()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = deviceRows });
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> refused = await PromoteAsync(meter, caller, AuthorizationScope.RootId);

        Assert.Equal(ErrorType.Forbidden, refused.FirstError.Type);
    }

    [Fact]
    public async Task Empty_device_list_can_be_promoted()
    {
        Meter meter = await MeterAsync(new() { Firmware = oldRows, Device = [] });

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> promoted = await PromoteAsync(meter);

        Assert.False(promoted.IsError, Describe(promoted));
        FirmwareObjectListResponse list = (await LoadAsync(meter)).Value;
        Assert.Empty(list.Objects);
        AssertPromotedFrom(meter, list);
        Assert.Equal(ObjectListState.Matches, await StateAsync(meter));
    }

    // A Discover that lands between the validator and the handler: the handler judges, and writes, what it read itself.
    [Fact]
    public async Task Handler_judges_the_read_it_writes()
    {
        Meter refused = await MeterAsync(new() { Firmware = oldRows });
        Meter replaced = await MeterAsync(new() { Firmware = oldRows });
        DateTime later = readAt.AddHours(1);
        var reader = new ScriptedReader();
        reader.Answers[refused.ProfileId] = new(
        [
            new DeviceObjectList(readAt, Expected, deviceRows),
            new DeviceObjectList(later, "2.0.0", [serial]),
        ]);
        reader.Answers[replaced.ProfileId] = new(
        [
            new DeviceObjectList(readAt, Expected, deviceRows),
            new DeviceObjectList(later, Expected, [serial]),
        ]);
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IDeviceObjectListReader>(reader)));
        Versioned<FirmwareObjectListResponse> before = await LoadAsync(refused);

        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> first = await PromoteOnAsync(host.Services, refused);
        ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>> second = await PromoteOnAsync(host.Services, replaced);

        AssertRefused(first.ErrorsOrEmptyList, nameof(PromoteBlock.DiscoveredUnderOther));
        await AssertUnchangedAsync(refused, before);
        Assert.False(second.IsError, Describe(second));
        FirmwareObjectListResponse list = (await LoadAsync(replaced)).Value;
        Assert.Equal(serial, Assert.Single(list.Objects));
        Assert.Equal(later, list.PromotedReadAtUtc);
        Assert.All(reader.Answers.Values, Assert.Empty);
    }

    [Theory]
    [MemberData(nameof(ObjectListCases.All), MemberType = typeof(ObjectListCases))]
    public async Task Query_and_list_column_agree(string name, CosemObjectRow[]? firmware, CosemObjectRow[]? device, ObjectListState expected)
    {
        Meter meter = await MeterAsync(new() { Firmware = firmware, Device = device });

        CosemObjectListResponse answer = await QueryAsync(meter);
        ObjectListState listed = await StateAsync(meter);

        Assert.True(expected == listed, $"List, {name}: expected {expected}, got {listed}.");
        Assert.True(expected == answer.Firmware.Comparison.State, $"Query, {name}: expected {expected}, got {answer.Firmware.Comparison.State}.");
        Assert.Equal(device is null ? null : readAt, answer.ReadAtUtc);
        Assert.Equal(device?.Length ?? 0, answer.Objects.Count);
        Assert.Equal(meter.FirmwareId, answer.Firmware.FirmwareVersionId);
        Assert.Equal(Expected, answer.Firmware.Version);
        Assert.Equal(Expected, answer.Firmware.ReportedFirmware);
        Assert.Equal(device is null ? null : Expected, answer.Firmware.ReadFirmware);
        Assert.Equal(
            firmware?.OrderBy(row => row.ClassId).ThenBy(row => row.Obis, StringComparer.Ordinal), answer.Firmware.Objects);
        Assert.Equal(device is null ? PromoteBlock.NotDiscovered : PromoteBlock.None, answer.Firmware.PromoteBlock);
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------

    /// <summary>A firmware and a device: by default everything a promote needs but the rows.</summary>
    private sealed record Setup
    {
        /// <summary>The firmware's list; null for none.</summary>
        public CosemObjectRow[]? Firmware { get; init; }

        /// <summary>The rows the meter listed; null for never discovered.</summary>
        public CosemObjectRow[]? Device { get; init; }

        public bool Expects { get; init; } = true;

        public string? Reported { get; init; } = Expected;

        public string? ReadUnder { get; init; } = Expected;

        public Guid Scope { get; init; } = AuthorizationScope.RootId;
    }

    private sealed record Meter(Guid FirmwareId, Guid Profile, string DeviceText)
    {
        public FirmwareVersionReference Ref => new(FirmwareId);

        public DeviceProfileId ProfileId => new(Profile);
    }

    /// <summary>Answers each device's lists in turn, one a call.</summary>
    private sealed class ScriptedReader : IDeviceObjectListReader
    {
        public Dictionary<DeviceProfileId, Queue<DeviceObjectList>> Answers { get; } = [];

        public Task<DeviceObjectList> GetAsync(DeviceProfileId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Answers[id].Dequeue());
    }

    private static string Describe<T>(ErrorOr<T> result) => result.IsError ? $"{result.FirstError.Code}: {result.FirstError.Description}" : string.Empty;

    private static void AssertRefused(List<Error> errors, string code)
    {
        Error error = Assert.Single(errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(code, error.Code);
        Assert.DoesNotContain('{', error.Description);
    }

    private static void AssertPromotedFrom(Meter meter, FirmwareObjectListResponse list)
    {
        Assert.Equal(FirmwareObjectListSource.Promoted, list.Source);
        Assert.Equal(meter.Profile, list.PromotedFromProfileId);
        Assert.Equal(meter.DeviceText, list.PromotedFromDeviceText);
        Assert.Equal(readAt, list.PromotedReadAtUtc);
    }

    private async Task AssertUnchangedAsync(Meter meter, Versioned<FirmwareObjectListResponse> before)
    {
        Versioned<FirmwareObjectListResponse> after = await LoadAsync(meter);
        Assert.Equal(before.Version, after.Version);
        Assert.Equal(before.Value.Source, after.Value.Source);
        Assert.Equal(before.Value.Objects, after.Value.Objects);
    }

    private async Task AssertNoListAsync(Meter meter) => Assert.Equal(
        ErrorType.NotFound, (await Dispatch(d => d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(meter.Ref)))).FirstError.Type);

    private Task<T> Dispatch<T>(Func<ISerginDispatcher, Task<T>> send, IUserContext? caller = null, Guid? scopeId = null) =>
        DispatchOnAsync(factory.Services, send, caller, scopeId);

    private static async Task<T> DispatchOnAsync<T>(
        IServiceProvider services, Func<ISerginDispatcher, Task<T>> send, IUserContext? caller = null, Guid? scopeId = null)
    {
        using IServiceScope circuit = services.CreateScope();

        if (caller is not null)
        {
            circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } scope)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);
        }

        return await send(circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>());
    }

    /// <summary>Promotes at the list's current version, as the page would hold it.</summary>
    private Task<ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>>> PromoteAsync(
        Meter meter, IUserContext? caller = null, Guid? scopeId = null) => PromoteOnAsync(factory.Services, meter, caller, scopeId);

    private async Task<ErrorOr<Versioned<PromoteCosemObjectListCommandResponse>>> PromoteOnAsync(
        IServiceProvider services, Meter meter, IUserContext? caller = null, Guid? scopeId = null)
    {
        RowVersion version = (await LoadAsync(meter)).Version;

        return await DispatchOnAsync(
            services, d => d.SendVersionedAsync(new PromoteCosemObjectListCommand(meter.Ref, meter.ProfileId), version), caller, scopeId);
    }

    private Task<ErrorOr<CreateFirmwareObjectListCommandResponse>> CreateAsync(Meter meter, IUserContext? caller = null, Guid? scopeId = null) =>
        Dispatch(d => d.SendAsync(new CreateFirmwareObjectListCommand(meter.Ref, meter.ProfileId)), caller, scopeId);

    private async Task<Versioned<FirmwareObjectListResponse>> LoadAsync(Meter meter)
    {
        ErrorOr<Versioned<FirmwareObjectListResponse>> loaded =
            await Dispatch(d => d.SendVersionedAsync(new GetFirmwareObjectListQueryCommand(meter.Ref)));
        Assert.False(loaded.IsError, Describe(loaded));

        return loaded.Value;
    }

    private async Task<CosemObjectListResponse> QueryAsync(Meter meter)
    {
        ErrorOr<CosemObjectListResponse> answer = await Dispatch(d => d.SendAsync(new GetCosemObjectListQueryCommand(meter.ProfileId)));
        Assert.False(answer.IsError, Describe(answer));

        return answer.Value;
    }

    private async Task<ObjectListState> StateAsync(Meter meter)
    {
        ErrorOr<ListQueryResponse<GetDeviceProfileListItem>> listed = await Dispatch(d => d.SendAsync(
            new GetDeviceProfileListQueryCommand(Paggination.Create(50, 1), new Term(meter.DeviceText))));
        Assert.False(listed.IsError, Describe(listed));

        return Assert.Single(listed.Value.Data).ObjectListState;
    }

    private async Task<Meter> MeterAsync(Setup setup)
    {
        (Guid profile, Guid device) = await profiles.ProfileOnDeviceAsync(setup.Scope);
        var firmware = Guid.CreateVersion7();
        await ExecuteAsync(
            """
            INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc)
            SELECT @firmware, device_model_id, @version, now() FROM dc.device_profile WHERE id = @profile;

            UPDATE dc.device_profile
            SET expected_firmware_id = @expected, reported_firmware = @reported,
                reported_firmware_at_utc = CASE WHEN @reported::text IS NULL THEN NULL ELSE now() END
            WHERE id = @profile;
            """,
            new { firmware, version = Expected, profile, expected = setup.Expects ? firmware : (Guid?)null, reported = setup.Reported });

        if (setup.Firmware is { } listed)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version)
                VALUES (@firmware, 'Manual', now(), gen_random_uuid(), gen_random_uuid());
                """,
                new { firmware });

            foreach (CosemObjectRow row in listed)
            {
                await ExecuteAsync(
                    """
                    INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by)
                    VALUES (@firmware, @classId, @obis, @version, now(), gen_random_uuid());
                    """,
                    new { firmware, classId = (int)row.ClassId, obis = row.Obis, version = (short)row.Version });
            }
        }

        if (setup.Device is { } discovered)
        {
            await ExecuteAsync(
                """
                INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count, firmware)
                VALUES (@profile, @readAt, @count, @readUnder);
                """,
                new { profile, readAt, count = discovered.Length, readUnder = setup.ReadUnder });

            foreach (CosemObjectRow row in discovered)
            {
                await ExecuteAsync(
                    """
                    INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
                    VALUES (@profile, @classId, @version, @obis, '[]'::jsonb, '[]'::jsonb, @readAt);
                    """,
                    new { profile, classId = (int)row.ClassId, version = (short)row.Version, obis = row.Obis, readAt });
            }
        }

        using IServiceScope scope = factory.Services.CreateScope();
        Device copy = (await scope.ServiceProvider.GetRequiredService<IDeviceRepository>().GetDeviceAsync(new DeviceReference(device)))!;

        return new Meter(firmware, profile, copy.DeviceIdText);
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }
}
