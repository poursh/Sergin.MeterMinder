using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The four COSEM reads check <c>cosem-read</c> on the current scope, as the COSEM writes do: a right held only on another
/// scope passes the pipeline (the profile has no scope) but is refused here, with the code the writes return, after the
/// device is found in reach (out of reach stays not found).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemReadScopeTests(SerginWebApiFactory<Program> factory)
{
    private const string Obis = "0-0:1.0.0.255";

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task ObjectList_WithoutCosemReadOnScope_RefusedNotPermittedOnScope()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithoutRightAsync();

        AssertRefused(await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)), caller, tree.North));
    }

    [Fact]
    public async Task ObjectList_WithCosemReadOnScope_Answers()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithRightAsync();

        ErrorOr<CosemObjectListResponse> result = await SendAsync(new GetCosemObjectListQueryCommand(new DeviceProfileId(profile)), caller, tree.North);

        Assert.False(result.IsError, result.IsError ? result.FirstError.Code : null);
    }

    [Fact]
    public async Task ObjectValues_WithoutCosemReadOnScope_RefusedNotPermittedOnScope()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithoutRightAsync();

        AssertRefused(await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(profile), 3, Obis), caller, tree.North));
    }

    [Fact]
    public async Task ObjectValues_WithCosemReadOnScope_Answers()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithRightAsync();

        ErrorOr<CosemObjectValuesResponse> result =
            await SendAsync(new GetCosemObjectValuesQueryCommand(new DeviceProfileId(profile), 3, Obis), caller, tree.North);

        Assert.False(result.IsError, result.IsError ? result.FirstError.Code : null);
    }

    [Fact]
    public async Task Requests_WithoutCosemReadOnScope_RefusedNotPermittedOnScope()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithoutRightAsync();

        AssertRefused(await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(profile), null, 1), caller, tree.North));
    }

    [Fact]
    public async Task Requests_WithCosemReadOnScope_Answers()
    {
        (RbacScenario tree, Guid profile, Guid _, TestCaller caller) = await WithRightAsync();

        ErrorOr<CosemRequestsResponse> result =
            await SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(profile), null, 1), caller, tree.North);

        Assert.False(result.IsError, result.IsError ? result.FirstError.Code : null);
    }

    // Review focus 4: the page opened by URL shows no objects to a person without the right on the current scope. The page's
    // query names a DM device, so the pipeline checks its right on the current scope already (General.Forbidden); no handler
    // check is needed.
    [Fact]
    public async Task Page_WithoutCosemReadOnScope_Refused()
    {
        (RbacScenario tree, Guid _, Guid device, TestCaller caller) = await WithoutRightAsync();

        ErrorOr<CosemPageResponse> result = await SendAsync(new GetCosemPageQueryCommand(device), caller, tree.North);

        Assert.True(result.IsError);
        Assert.Equal(ErrorType.Forbidden, result.FirstError.Type);
    }

    [Fact]
    public async Task Page_WithCosemReadOnScope_Answers()
    {
        (RbacScenario tree, Guid _, Guid device, TestCaller caller) = await WithRightAsync();

        ErrorOr<CosemPageResponse> result = await SendAsync(new GetCosemPageQueryCommand(device), caller, tree.North);

        Assert.False(result.IsError, result.IsError ? result.FirstError.Code : null);
    }

    private static void AssertRefused<T>(ErrorOr<T> result)
    {
        Assert.True(result.IsError);
        Assert.Equal(CosemErrorCodes.NotPermittedOnScope, Assert.Single(result.Errors).Code);
        Assert.False(string.IsNullOrWhiteSpace(result.FirstError.Description));
    }

    // The right is held on South only; the device is in North's reach.
    private async Task<(RbacScenario Tree, Guid Profile, Guid Device, TestCaller Caller)> WithoutRightAsync()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        Guid elsewhere = await tree.CreateRoleAsync(
            tree.South, $"cosem-{Guid.CreateVersion7():N}"[..20], inheritable: true, DeviceProfilePermissions.CosemRead.Permission);
        Assert.False((await tree.AssignAsync(caller.Id.Value, elsewhere, tree.South, includeSubtree: true)).IsError);

        return (tree, profile, device, caller);
    }

    private async Task<(RbacScenario Tree, Guid Profile, Guid Device, TestCaller Caller)> WithRightAsync()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        return (tree, profile, device, caller);
    }

    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IQuery<TResponse> query, IUserContext caller, Guid scopeId)
    {
        using IServiceScope circuit = factory.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(query);
    }
}
