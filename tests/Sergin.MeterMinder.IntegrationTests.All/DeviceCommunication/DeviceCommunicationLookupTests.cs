using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetAudit;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The two lookups DeviceManagement's pages load their Connector panels through: the device profile by DeviceManagement's
/// device id (reach, then the read right on the device's scope, then the profile) and the model profile by the model id,
/// with the count of devices that inherit at least one key.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceCommunicationLookupTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task By_device_returns_profile_with_version()
    {
        (Guid profile, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(AuthorizationScope.RootId);
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<DeviceProfileQueryResponse>> byId =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        ErrorOr<Versioned<DeviceProfileQueryResponse>> byDevice =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device));

        Assert.False(byDevice.IsError, byDevice.IsError ? byDevice.FirstError.Code : string.Empty);
        Assert.Equal(byId.Value.Value, byDevice.Value.Value);
        Assert.Equal(byId.Value.Version, byDevice.Value.Version);
    }

    [Fact]
    public async Task By_device_without_profile_is_not_opened()
    {
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();
        using IServiceScope scope = factory.Services.CreateScope();

        ErrorOr<Versioned<DeviceProfileQueryResponse>> sent = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device));

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.NotFound, sent.FirstError.Type);
        Assert.Equal(DeviceProfileErrorCodes.NotOpened, sent.FirstError.Code);
    }

    [Fact]
    public async Task By_device_out_of_reach_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> sent =
            await SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device), caller, tree.North);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.NotFound, sent.FirstError.Type);
        Assert.NotEqual(DeviceProfileErrorCodes.NotOpened, sent.FirstError.Code);
    }

    [Fact]
    public async Task By_device_read_right_only_on_other_scope_is_forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> sent =
            await SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device), caller, tree.North);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.Forbidden, sent.FirstError.Type);
        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, sent.FirstError.Code);
    }

    [Fact]
    public async Task By_device_with_read_right_on_device_scope_passes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> sent =
            await SendVersionedAsync(new GetDeviceProfileByDeviceIdQueryCommand(device), caller, tree.North);

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Code : string.Empty);
    }

    [Fact]
    public async Task Audit_read_right_only_on_other_scope_is_forbidden()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Read.Permission);

        ErrorOr<AuditInfo> sent = await SendAsync(new GetDeviceProfileAuditQueryCommand(new DeviceProfileId(profile)), caller, tree.North);

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.Forbidden, sent.FirstError.Type);
        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, sent.FirstError.Code);
    }

    [Fact]
    public async Task Audit_read_right_on_device_scope_passes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<AuditInfo> sent = await SendAsync(new GetDeviceProfileAuditQueryCommand(new DeviceProfileId(profile)), caller, tree.North);

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Code : string.Empty);
    }

    [Fact]
    public async Task By_model_counts_inheriting_devices()
    {
        var model = new DeviceModelReference(Guid.CreateVersion7());
        await OpenModelProfileAsync(model, defaultKeys: 3);
        await OpenDeviceProfileAsync(model, ownKeys: 0);
        await OpenDeviceProfileAsync(model, ownKeys: 1);
        await OpenDeviceProfileAsync(model, ownKeys: 3);
        using IServiceScope scope = factory.Services.CreateScope();

        ErrorOr<Versioned<DeviceModelConnectionResponse>> sent = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(model.Value));

        Assert.False(sent.IsError, sent.IsError ? sent.FirstError.Code : string.Empty);
        Assert.Equal(2, sent.Value.Value.InheritingDeviceCount);
        Assert.Equal(3, sent.Value.Value.Profile.DeviceCount);
        Assert.Equal(model.Value, sent.Value.Value.Profile.DeviceModelId);
    }

    // A device lacking a key is inheriting only where the model has a default of that kind to give it.
    [Fact]
    public async Task By_model_counts_only_devices_missing_a_key_the_model_has_a_default_for()
    {
        var noDefaults = new DeviceModelReference(Guid.CreateVersion7());
        await OpenModelProfileAsync(noDefaults, defaultKeys: 0);
        await OpenDeviceProfileAsync(noDefaults, ownKeys: 0);
        await OpenDeviceProfileAsync(noDefaults, ownKeys: 1);
        var encryptionOnly = new DeviceModelReference(Guid.CreateVersion7());
        await OpenModelProfileAsync(encryptionOnly, defaultKeys: 1);
        await OpenDeviceProfileAsync(encryptionOnly, ownKeys: 0);
        await OpenDeviceProfileAsync(encryptionOnly, ownKeys: 1);
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<DeviceModelConnectionResponse>> none =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(noDefaults.Value));
        ErrorOr<Versioned<DeviceModelConnectionResponse>> partial =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(encryptionOnly.Value));

        Assert.Equal(0, none.Value.Value.InheritingDeviceCount);
        Assert.Equal(1, partial.Value.Value.InheritingDeviceCount);
    }

    [Fact]
    public async Task By_model_without_profile_is_not_opened()
    {
        using IServiceScope scope = factory.Services.CreateScope();

        ErrorOr<Versioned<DeviceModelConnectionResponse>> sent = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceModelProfileByModelIdQueryCommand(Guid.CreateVersion7()));

        Assert.True(sent.IsError);
        Assert.Equal(ErrorType.NotFound, sent.FirstError.Type);
        Assert.Equal(DeviceModelProfileErrorCodes.NotOpened, sent.FirstError.Code);
    }

    /// <summary>A model profile with default keys, in the order encryption, authentication, master.</summary>
    private async Task OpenModelProfileAsync(DeviceModelReference model, int defaultKeys = 0)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceModelProfile.Open(model, DeviceStandardCode.Generic);
        profile.SetDefaultKeys(
            defaultKeys > 0 ? NewKey() : null,
            defaultKeys > 1 ? NewKey() : null,
            defaultKeys > 2 ? NewKey() : null);
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    /// <summary>A live device profile on the model with its own keys, in the order encryption, authentication, master.</summary>
    private async Task OpenDeviceProfileAsync(DeviceModelReference model, int ownKeys)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), model, new LogicalDeviceName($"m-{Guid.CreateVersion7():N}"[..16]));
        profile.SetKeys(
            ownKeys > 0 ? NewKey() : null,
            ownKeys > 1 ? NewKey() : null,
            ownKeys > 2 ? NewKey() : null,
            model: null);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));

    private static async Task GrantAsync(RbacScenario tree, TestCaller caller, Guid scope, params Permission[] permissions)
    {
        Guid role = await tree.CreateRoleAsync(scope, $"lookup-{Guid.CreateVersion7():N}"[..20], inheritable: true, permissions);
        Assert.False((await tree.AssignAsync(caller.Id.Value, role, scope, includeSubtree: true)).IsError);
    }

    private async Task<ErrorOr<Versioned<T>>> SendVersionedAsync<T>(
        MediatR.IRequest<ErrorOr<T>> query, IUserContext caller, Guid scope)
    {
        using IServiceScope circuit = CircuitFor(caller, scope);

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendVersionedAsync(query);
    }

    private async Task<ErrorOr<T>> SendAsync<T>(MediatR.IRequest<ErrorOr<T>> query, IUserContext caller, Guid scope)
    {
        using IServiceScope circuit = CircuitFor(caller, scope);

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(query);
    }

    private IServiceScope CircuitFor(IUserContext caller, Guid scope)
    {
        IServiceScope circuit = factory.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);

        return circuit;
    }
}
