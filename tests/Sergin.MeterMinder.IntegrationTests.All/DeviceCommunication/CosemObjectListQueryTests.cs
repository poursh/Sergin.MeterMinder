using System.Data.Common;
using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Discovery;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The object list a profile's meter reported, read from <c>dc.cosem_object</c>.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemObjectListQueryTests(SerginWebApiFactory<Program> factory)
{
    private const string ClockObis = "0-0:1.0.0.255";
    private const string RegisterObis = "1-0:1.8.0.255";

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task Empty_when_nothing_stored()
    {
        (Guid profile, _) = await profiles.ReadyProfileAsync();

        ErrorOr<CosemObjectListResponse> result = await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        Assert.Null(result.Value.ReadAtUtc);
        Assert.Empty(result.Value.Objects);
        Assert.Null(result.Value.Firmware.Objects);
        Assert.Equal(ObjectListState.NoFirmwareList, result.Value.Firmware.Comparison.State);
        Assert.Equal(PromoteBlock.NoExpectedFirmware, result.Value.Firmware.PromoteBlock);
    }

    // The time is the read record's, so a meter that listed nothing differs from one never read.
    [Fact]
    public async Task Empty_list_has_its_read_time()
    {
        (Guid profile, _) = await profiles.ReadyProfileAsync();
        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@Id, now(), 0);", profile);

        ErrorOr<CosemObjectListResponse> result = await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        Assert.NotNull(result.Value.ReadAtUtc);
        Assert.Empty(result.Value.Objects);
    }

    [Fact]
    public async Task Returns_stored_objects_with_access()
    {
        (Guid profile, _) = await profiles.ReadyProfileAsync();
        DateTime readAt = DateTime.UtcNow.AddMinutes(-5);
        await InsertAsync(profile, 3, 0, RegisterObis, """[{"index":1,"mode":1},{"index":2,"mode":3}]""", "[]", readAt);
        await InsertAsync(profile, 8, 0, ClockObis, """[{"index":2,"mode":3}]""", """[{"index":1,"mode":1}]""", readAt);

        ErrorOr<CosemObjectListResponse> result = await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        Assert.Equal(readAt, result.Value.ReadAtUtc!.Value, TimeSpan.FromMilliseconds(1));
        Assert.Collection(
            result.Value.Objects,
            register =>
            {
                Assert.Equal(3, register.ClassId);
                Assert.Equal(RegisterObis, register.Obis);
                Assert.Equal([new CosemAccessItem(1, 1), new CosemAccessItem(2, 3)], register.Attributes);
                Assert.Empty(register.Methods);
            },
            clock =>
            {
                Assert.Equal(8, clock.ClassId);
                Assert.Equal(ClockObis, clock.Obis);
                Assert.Equal([new CosemAccessItem(2, 3)], clock.Attributes);
                Assert.Equal([new CosemAccessItem(1, 1)], clock.Methods);
            });
    }

    [Fact]
    public async Task Retired_profile_is_not_found()
    {
        (Guid profile, _) = await profiles.ReadyProfileAsync();
        await InsertAsync(profile, 8, 0, ClockObis, "[]", "[]", DateTime.UtcNow);
        await ExecuteAsync("UPDATE dc.device_profile SET deleted_at_utc = now(), deleted_by = created_by WHERE id = @Id;", profile);

        ErrorOr<CosemObjectListResponse> result = await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)));

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.NotFound, result.FirstError.Type);
    }

    [Fact]
    public async Task Out_of_reach_device_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid inReach, _) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (Guid outOfReach, _) = await profiles.ReadyProfileAsync(tree.South);
        await InsertAsync(inReach, 8, 0, ClockObis, "[]", "[]", DateTime.UtcNow);
        await InsertAsync(outOfReach, 8, 0, ClockObis, "[]", "[]", DateTime.UtcNow);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        ErrorOr<CosemObjectListResponse> refused =
            await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(outOfReach)), caller, tree.North);
        ErrorOr<CosemObjectListResponse> reached =
            await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(inReach)), caller, tree.North);

        Assert.True(refused.IsError);
        Assert.Equal(ErrorType.NotFound, refused.FirstError.Type);
        Assert.False(reached.IsError, reached.IsError ? reached.FirstError.Description : null);
        Assert.Single(reached.Value.Objects);
    }

    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(
        Sergin.SharedKernel.Application.Commands.Queries.IQuery<TResponse> query, IUserContext? caller = null, Guid? scopeId = null)
    {
        using IServiceScope circuit = factory.Services.CreateScope();

        if (caller is not null)
        {
            circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        }

        if (scopeId is { } scope)
        {
            circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);
        }

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(query);
    }

    private async Task ExecuteAsync(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(sql, new { Id = id });
    }

    // An object and its read record, as a successful Discover stores them.
    private async Task InsertAsync(
        Guid profile, int classId, int version, string obis, string attributes, string methods, DateTime readAtUtc)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
            VALUES (@Profile, @ClassId, @Version, @Obis, @Attributes::jsonb, @Methods::jsonb, @ReadAt);

            INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count)
            VALUES (@Profile, @ReadAt, 1)
            ON CONFLICT (device_profile_id) DO UPDATE SET object_count = dc.device_object_list_read.object_count + 1;
            """,
            new { Profile = profile, ClassId = classId, Version = (short)version, Obis = obis, Attributes = attributes, Methods = methods, ReadAt = readAtUtc });
    }
}
