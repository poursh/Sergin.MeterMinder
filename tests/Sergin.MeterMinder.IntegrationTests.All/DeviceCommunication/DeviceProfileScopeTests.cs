using ErrorOr;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearConnectionProfile;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile's edit commands check their right on the scope the device is reached through, not on the unscoped
/// profile (where a grant on any scope passes): a right held only on another scope is refused, the same right on the device's
/// scope passes, and a device out of the caller's reach reads as a profile that does not exist. The read by id refuses the same way.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileScopeTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Update_set_keys_clear_key_clear_connection_profile_refused_with_right_only_on_another_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Update.Permission, DeviceProfilePermissions.Keys.Permission);

        foreach (ErrorOr<object> sent in await SendAllAsync(profile, caller, tree.North))
        {
            Assert.True(sent.IsError);
            Assert.Contains(sent.Errors, error => error.Type == ErrorType.Validation && error.Code == DeviceProfileErrorCodes.NotPermittedOnScope);
            Assert.All(sent.Errors, error => Assert.False(string.IsNullOrWhiteSpace(error.Description)));
        }
    }

    [Fact]
    public async Task Same_commands_pass_with_right_on_device_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Update.Permission, DeviceProfilePermissions.Keys.Permission);

        foreach (ErrorOr<object> sent in await SendAllAsync(profile, caller, tree.North))
        {
            Assert.False(sent.IsError, sent.IsError ? $"{sent.FirstError.Code}: {sent.FirstError.Description}" : string.Empty);
        }
    }

    [Fact]
    public async Task Profile_of_device_out_of_reach_reads_as_missing()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Update.Permission, DeviceProfilePermissions.Keys.Permission);

        ErrorOr<UpdateDeviceProfileCommandResponse> sent = await SendAsync(
            new UpdateDeviceProfileCommand(new DeviceProfileId(profile), null, null, null), caller, tree.North);

        // Out of reach reads as a profile that does not exist, the way the COSEM start refuses it: a validation error on Id.
        Assert.True(sent.IsError);
        Error error = Assert.Single(sent.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(UpdateDeviceProfileCommand.Id), error.Code);
    }

    // The scope rules stop at the first refusal, but the field rules behind them all report.
    [Fact]
    public async Task Update_and_set_keys_report_every_invalid_field_when_the_scope_passes()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Update.Permission, DeviceProfilePermissions.Keys.Permission);
        DeviceProfileId id = new(profile);

        ErrorOr<UpdateDeviceProfileCommandResponse> update = await SendAsync(
            new UpdateDeviceProfileCommand(id, null, "not-a-title", new ConnectionProfileId(Guid.CreateVersion7())), caller, tree.North);
        ErrorOr<SetDeviceKeysCommandResponse> keys = await SendAsync(new SetDeviceKeysCommand(id, "zz", "yy", null), caller, tree.North);

        Assert.True(update.IsError);
        Assert.Contains(update.Errors, error => error.Code == nameof(UpdateDeviceProfileCommand.SystemTitleHex));
        Assert.Contains(update.Errors, error => error.Code == nameof(UpdateDeviceProfileCommand.ConnectionProfileId));
        Assert.True(keys.IsError);
        Assert.Contains(keys.Errors, error => error.Code == nameof(SetDeviceKeysCommand.EncryptionKeyHex));
        Assert.Contains(keys.Errors, error => error.Code == nameof(SetDeviceKeysCommand.AuthenticationKeyHex));
    }

    [Fact]
    public async Task Field_errors_do_not_show_past_a_scope_refusal()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Update.Permission, DeviceProfilePermissions.Keys.Permission);
        DeviceProfileId id = new(profile);

        ErrorOr<UpdateDeviceProfileCommandResponse> update = await SendAsync(
            new UpdateDeviceProfileCommand(id, null, "not-a-title", new ConnectionProfileId(Guid.CreateVersion7())), caller, tree.North);
        ErrorOr<SetDeviceKeysCommandResponse> keys = await SendAsync(new SetDeviceKeysCommand(id, "zz", "yy", null), caller, tree.North);

        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, Assert.Single(update.Errors).Code);
        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, Assert.Single(keys.Errors).Code);
    }

    [Fact]
    public async Task Caller_without_the_right_on_the_device_scope_is_refused()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Keys.Permission);
        DeviceProfileId id = new(profile);

        // The empty password is no error of its own: the refusal is the whole answer.
        ErrorOr<SetDevicePasswordCommandResponse> set = await SendAsync(new SetDevicePasswordCommand(id, string.Empty), caller, tree.North);
        ErrorOr<ClearDevicePasswordCommandResponse> clear = await SendAsync(new ClearDevicePasswordCommand(id), caller, tree.North);

        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, Assert.Single(set.Errors).Code);
        Assert.Equal(DeviceProfileErrorCodes.NotPermittedOnScope, Assert.Single(clear.Errors).Code);
    }

    [Fact]
    public async Task Read_by_id_of_device_out_of_reach_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> read = await ReadAsync(profile, caller, tree.North);

        Assert.True(read.IsError);
        Assert.Equal(ErrorType.NotFound, read.FirstError.Type);
    }

    [Fact]
    public async Task Read_by_id_refused_with_read_right_only_on_another_scope()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, _) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);
        await GrantAsync(tree, caller, tree.South, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> read = await ReadAsync(profile, caller, tree.North);

        Assert.True(read.IsError);
        Assert.Equal((ErrorType.Forbidden, DeviceProfileErrorCodes.NotPermittedOnScope), (read.FirstError.Type, read.FirstError.Code));
    }

    // Reach is asked of DM's read, which publishes the DM device's version: the profile's own must still be the one that goes out.
    [Fact]
    public async Task Read_by_id_with_read_right_on_device_scope_gives_the_profile_at_its_own_version()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (Guid profile, Guid device) = await new CosemCommandValidationTests(factory).ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission);

        ErrorOr<Versioned<DeviceProfileQueryResponse>> read = await ReadAsync(profile, caller, tree.North);

        Assert.False(read.IsError, read.IsError ? read.FirstError.Description : string.Empty);
        Assert.Equal((profile, device), (read.Value.Value.Id, read.Value.Value.DeviceId));

        using IServiceScope scope = factory.Services.CreateScope();
        Versioned<DeviceProfileQueryResponse>? stored = await scope.ServiceProvider.GetRequiredService<IGetDeviceProfileQueryRepository>()
            .GetDeviceProfileById(new DeviceProfileId(profile));
        Assert.Equal(stored!.Version, read.Value.Version);
    }

    private async Task<ErrorOr<Versioned<DeviceProfileQueryResponse>>> ReadAsync(Guid profile, IUserContext caller, Guid scope)
    {
        using IServiceScope circuit = factory.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
    }

    private static async Task GrantAsync(RbacScenario tree, TestCaller caller, Guid scope, params Permission[] permissions)
    {
        Guid role = await tree.CreateRoleAsync(scope, $"profile-{Guid.CreateVersion7():N}"[..20], inheritable: true, permissions);
        Assert.False((await tree.AssignAsync(caller.Id.Value, role, scope, includeSubtree: true)).IsError);
    }

    private async Task<List<ErrorOr<object>>> SendAllAsync(Guid profile, IUserContext caller, Guid scope)
    {
        DeviceProfileId id = new(profile);

        return
        [
            Box(await SendAsync(new UpdateDeviceProfileCommand(id, null, null, null), caller, scope)),
            Box(await SendAsync(new SetDeviceKeysCommand(id, DeviceProfileCommandTests.KeyA, null, null), caller, scope)),
            Box(await SendAsync(new ClearDeviceKeyCommand(id, DeviceKeyKind.Encryption), caller, scope)),
            Box(await SendAsync(new ClearDeviceConnectionProfileCommand(id), caller, scope)),
            Box(await SendAsync(new SetDevicePasswordCommand(id, "secret"), caller, scope)),
            Box(await SendAsync(new ClearDevicePasswordCommand(id), caller, scope)),
        ];
    }

    private static ErrorOr<object> Box<T>(ErrorOr<T> result)
    {
        if (result.IsError)
        {
            return result.Errors;
        }

        return (object)result.Value;
    }

    /// <summary>Sends the command as a page would: at the version the profile has now, as <paramref name="caller"/> on <paramref name="scope"/>.</summary>
    private async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> command, IUserContext caller, Guid scope)
    {
        RowVersion version = await VersionOfAsync(((IEntityTarget<DeviceProfile, DeviceProfileId>)command).Id);

        using IServiceScope circuit = factory.Services.CreateScope();
        circuit.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        circuit.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scope);

        return (await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendVersionedAsync(command, version))
            .Then(sent => sent.Value);
    }

    private async Task<RowVersion> VersionOfAsync(DeviceProfileId profile)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(profile));

        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return loaded.Value.Version;
    }
}
