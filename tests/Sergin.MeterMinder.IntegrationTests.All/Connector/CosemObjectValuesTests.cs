using System.Data.Common;
using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>The latest successful Get of each attribute of one object, read from the request history.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemObjectValuesTests(SerginWebApiFactory<Program> factory)
{
    private const string Obis = "1-0:1.8.0.255";
    private const string DottedObis = "1.0.1.8.0.255";

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task Latest_values_return_newest_succeeded_get_per_index()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        DateTime now = DateTime.UtcNow;
        await InsertAsync(profile, device, Obis, 2, "get", "succeeded", "<Old />", now.AddMinutes(-10));
        await InsertAsync(profile, device, Obis, 2, "get", "succeeded", "<New />", now.AddMinutes(-1));
        await InsertAsync(profile, device, Obis, 3, "get", "succeeded", "<Scaler />", now.AddMinutes(-5));

        ErrorOr<CosemObjectValuesResponse> result = await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(profile), Obis));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        Assert.Collection(
            result.Value.Values,
            two =>
            {
                Assert.Equal(2, two.Index);
                Assert.Equal("<New />", two.ResultXml);
            },
            three =>
            {
                Assert.Equal(3, three.Index);
                Assert.Equal("<Scaler />", three.ResultXml);
            });
    }

    [Fact]
    public async Task Failed_and_set_rows_are_ignored()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        DateTime now = DateTime.UtcNow;
        await InsertAsync(profile, device, Obis, 2, "get", "succeeded", "<Good />", now.AddMinutes(-10));
        await InsertAsync(profile, device, Obis, 2, "get", "failed", "<Failed />", now.AddMinutes(-1));
        await InsertAsync(profile, device, Obis, 2, "set", "succeeded", "<Set />", now.AddMinutes(-2));
        await InsertAsync(profile, device, Obis, 3, "get", "succeeded", null, now.AddMinutes(-2));

        ErrorOr<CosemObjectValuesResponse> result = await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(profile), Obis));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        CosemAttributeValue only = Assert.Single(result.Value.Values);
        Assert.Equal(2, only.Index);
        Assert.Equal("<Good />", only.ResultXml);
    }

    [Fact]
    public async Task Dotted_obis_rows_are_found()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        await InsertAsync(profile, device, DottedObis, 2, "get", "succeeded", "<Dotted />", DateTime.UtcNow.AddMinutes(-3));
        await InsertAsync(profile, device, "1-0:2.8.0.255", 2, "get", "succeeded", "<Other />", DateTime.UtcNow.AddMinutes(-3));

        ErrorOr<CosemObjectValuesResponse> result = await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(profile), DottedObis));

        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : null);
        Assert.Equal("<Dotted />", Assert.Single(result.Value.Values).ResultXml);
    }

    [Fact]
    public async Task Out_of_reach_device_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid inReach, Guid inDevice) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (Guid outOfReach, Guid outDevice) = await profiles.ReadyProfileAsync(tree.South);
        await InsertAsync(inReach, inDevice, Obis, 2, "get", "succeeded", "<In />", DateTime.UtcNow);
        await InsertAsync(outOfReach, outDevice, Obis, 2, "get", "succeeded", "<Out />", DateTime.UtcNow);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        ErrorOr<CosemObjectValuesResponse> refused =
            await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(outOfReach), Obis), caller, tree.North);
        ErrorOr<CosemObjectValuesResponse> reached =
            await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(inReach), Obis), caller, tree.North);

        Assert.True(refused.IsError);
        Assert.Equal(ErrorType.NotFound, refused.FirstError.Type);
        Assert.False(reached.IsError, reached.IsError ? reached.FirstError.Description : null);
        Assert.Equal("<In />", Assert.Single(reached.Value.Values).ResultXml);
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

    private async Task InsertAsync(
        Guid profile, Guid device, string obis, int index, string operation, string status, string? resultXml, DateTime completedAtUtc)
    {
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO cn.cosem_request
                (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                 obis, "index", status, result_xml, requested_by_user_id, requested_at_utc, completed_at_utc)
            VALUES
                (@Id, @Profile, @Device, 'LDN-1', @RunId, @ItemId, @Operation, 3, @Obis, @Index, @Status, @ResultXml, @User,
                 @CompletedAt, @CompletedAt);
            """,
            new
            {
                Id = Guid.CreateVersion7(),
                Profile = profile,
                Device = device,
                RunId = runId,
                ItemId = itemId,
                Operation = operation,
                Obis = obis,
                Index = index,
                Status = status,
                ResultXml = resultXml,
                User = Guid.CreateVersion7(),
                CompletedAt = completedAtUtc,
            });
    }
}
