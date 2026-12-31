using System.Security.Cryptography;
using System.Text.Json;
using ErrorOr;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearKey;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetByModel;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetKeys;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.ClearPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetByDevice;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceManagement.Application.Contracts.Manufacturers.DeviceModels.Commands.Add;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Concurrency;
using Sergin.MeterMinder.IntegrationTests.All.Lists;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The password a Goldcard DCU signs in with, set and cleared on the device and on its model through
/// <see cref="ISerginDispatcher"/>: the rights and the expected version are those of the keys, a refused password is not
/// repeated, and the reads say where it comes from and never what it is.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DevicePasswordCommandTests(SerginWebApiFactory<Program> factory)
{
    private const string OwnPassword = "own secret-1";
    private const string ModelPassword = "model secret-2";

    private readonly DeviceProfileCommandTests commands = new(factory);

    [Fact]
    public async Task Set_password_makes_the_dcu_ready()
    {
        Dcu dcu = await OpenDcuAsync();
        Assert.Equal(DeviceProfilePendingReason.PasswordMissing, (await commands.LoadAsync(dcu.Profile.Value)).PendingReason);

        ErrorOr<Versioned<SetDevicePasswordCommandResponse>> sent = await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, OwnPassword));

        AssertSucceeded(sent);
        Assert.Equal(dcu.Profile.Value, sent.Value.Value.Id);
        DeviceProfile stored = await commands.LoadAsync(dcu.Profile.Value);
        Assert.Equal(DeviceProfileStatus.Ready, stored.Status);
        Assert.Equal(new DevicePassword(OwnPassword), stored.Password);
    }

    [Fact]
    public async Task Clear_password_falls_back_to_the_model()
    {
        Dcu dcu = await OpenDcuAsync();
        Assert.Equal(ValueSource.NotSet, (await ReadAsync(dcu.Profile)).PasswordSource);
        AssertSucceeded(await SendAsync(dcu.ModelProfile, new SetDefaultPasswordCommand(dcu.ModelProfile, ModelPassword)));
        AssertSucceeded(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, OwnPassword)));
        Assert.Equal(ValueSource.Own, (await ReadAsync(dcu.Profile)).PasswordSource);

        AssertSucceeded(await SendAsync(dcu.Profile, new ClearDevicePasswordCommand(dcu.Profile)));

        DeviceProfileQueryResponse inherits = await ReadAsync(dcu.Profile);
        Assert.Equal(ValueSource.FromModel, inherits.PasswordSource);
        Assert.Equal(nameof(DeviceProfileStatus.Ready), inherits.Status);

        AssertSucceeded(await SendAsync(dcu.ModelProfile, new ClearDefaultPasswordCommand(dcu.ModelProfile)));

        DeviceProfileQueryResponse without = await ReadAsync(dcu.Profile);
        Assert.Equal(ValueSource.NotSet, without.PasswordSource);
        Assert.Equal(DeviceProfilePendingReason.PasswordMissing, without.PendingReason);
    }

    [Fact]
    public async Task Blank_long_and_non_ascii_passwords_are_refused_without_repeating_them()
    {
        Dcu dcu = await OpenDcuAsync();

        foreach (string password in new[] { string.Empty, new string('x', DevicePassword.MaxLength + 1), "pa\u00DFword", "pass\tword" })
        {
            AssertRefused(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, password)), password);
            AssertRefused(await SendAsync(dcu.ModelProfile, new SetDefaultPasswordCommand(dcu.ModelProfile, password)), password);
        }

        Assert.Equal(ValueSource.NotSet, (await ReadAsync(dcu.Profile)).PasswordSource);
        AssertSucceeded(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, new string('x', DevicePassword.MaxLength))));
    }

    [Fact]
    public async Task Caller_without_the_keys_right_is_refused()
    {
        Dcu dcu = await OpenDcuAsync();
        AssertSucceeded(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, OwnPassword)));
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller updater = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.Update.Permission);

        ErrorOr<SetDevicePasswordCommandResponse> set = await tree.TrySendAsync(new SetDevicePasswordCommand(dcu.Profile, "another"), updater);
        ErrorOr<ClearDevicePasswordCommandResponse> clear = await tree.TrySendAsync(new ClearDevicePasswordCommand(dcu.Profile), updater);

        Assert.True(set.IsError);
        Assert.Equal(ErrorType.Forbidden, set.FirstError.Type);
        Assert.True(clear.IsError);
        Assert.Equal(ErrorType.Forbidden, clear.FirstError.Type);
        Assert.Equal(new DevicePassword(OwnPassword), (await commands.LoadAsync(dcu.Profile.Value)).Password);
    }

    [Fact]
    public async Task Old_version_is_a_conflict()
    {
        Dcu dcu = await OpenDcuAsync();
        AssertSucceeded(await SendAsync(dcu.ModelProfile, new SetDefaultPasswordCommand(dcu.ModelProfile, ModelPassword)));
        AssertSucceeded(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, OwnPassword)));
        var old = RowVersion.Create();

        AssertStale(await SendAtAsync(new SetDevicePasswordCommand(dcu.Profile, "another"), old));
        AssertStale(await SendAtAsync(new ClearDevicePasswordCommand(dcu.Profile), old));
        AssertStale(await SendAtAsync(new SetDefaultPasswordCommand(dcu.ModelProfile, "another"), old));
        AssertStale(await SendAtAsync(new ClearDefaultPasswordCommand(dcu.ModelProfile), old));

        Assert.Equal(new DevicePassword(OwnPassword), (await commands.LoadAsync(dcu.Profile.Value)).Password);
        Assert.True((await ReadModelAsync(dcu.ModelProfile)).PasswordSet);
    }

    [Fact]
    public async Task Responses_say_set_and_never_the_password()
    {
        Dcu dcu = await OpenDcuAsync();
        Assert.False((await ReadModelAsync(dcu.ModelProfile)).PasswordSet);
        var setDefault = new SetDefaultPasswordCommand(dcu.ModelProfile, ModelPassword);
        var setOwn = new SetDevicePasswordCommand(dcu.Profile, OwnPassword);
        AssertSucceeded(await SendAsync(dcu.ModelProfile, setDefault));
        AssertSucceeded(await SendAsync(dcu.Profile, setOwn));

        DeviceProfileQueryResponse device = await ReadAsync(dcu.Profile);
        DeviceProfileQueryResponse byDevice = await QueryAsync(new GetDeviceProfileByDeviceIdQueryCommand(dcu.Device));
        DeviceModelProfileQueryResponse model = await ReadModelAsync(dcu.ModelProfile);
        DeviceModelConnectionResponse byModel = await QueryAsync(new GetDeviceModelProfileByModelIdQueryCommand(dcu.Model));

        Assert.Equal(ValueSource.Own, device.PasswordSource);
        Assert.Equal(ValueSource.Own, byDevice.PasswordSource);
        Assert.True(model.PasswordSet);
        Assert.True(byModel.Profile.PasswordSet);
        Assert.All(
            [
                JsonSerializer.Serialize(device), JsonSerializer.Serialize(byDevice), JsonSerializer.Serialize(model), JsonSerializer.Serialize(byModel),
                setDefault.ToString(), setOwn.ToString(),
            ],
            text =>
            {
                Assert.DoesNotContain(OwnPassword, text, StringComparison.Ordinal);
                Assert.DoesNotContain(ModelPassword, text, StringComparison.Ordinal);
            });
    }

    [Fact]
    public async Task Meter_response_says_whether_its_gateway_signs_in()
    {
        Dcu dcu = await OpenDcuAsync();
        var meter = new DeviceProfileId(await commands.OpenProfileAsync());
        Assert.False((await ReadAsync(meter)).GatewaySignsIn);

        await ChangeAsync(meter, profile => profile.ApplyGateway(new DeviceReference(dcu.Device), DateTime.UtcNow));

        Assert.True((await ReadAsync(meter)).GatewaySignsIn);
        Assert.False((await ReadAsync(dcu.Profile)).GatewaySignsIn);

        AssertSucceeded(await SendAsync(dcu.ModelProfile, new UpdateDeviceModelProfileCommand(dcu.ModelProfile, Fid2Standard.StandardCode, null)));

        Assert.False((await ReadAsync(meter)).GatewaySignsIn);
    }

    [Fact]
    public async Task Inheriting_count_includes_the_password()
    {
        Dcu dcu = await OpenDcuAsync();
        Assert.Equal(0, await InheritingAsync(dcu.Model));

        AssertSucceeded(await SendAsync(dcu.ModelProfile, new SetDefaultPasswordCommand(dcu.ModelProfile, ModelPassword)));
        Assert.Equal(1, await InheritingAsync(dcu.Model));

        AssertSucceeded(await SendAsync(dcu.Profile, new SetDevicePasswordCommand(dcu.Profile, OwnPassword)));
        Assert.Equal(0, await InheritingAsync(dcu.Model));
    }

    // Left from another standard, neither is what the model's devices sign in with.
    [Fact]
    public async Task Inheriting_count_ignores_what_the_standard_does_not_sign_in_with()
    {
        Dcu dcu = await OpenDcuAsync();
        AssertSucceeded(await SendAsync(
            dcu.ModelProfile, new SetDefaultKeysCommand(dcu.ModelProfile, DeviceProfileCommandTests.KeyA, null, null)));
        Assert.Equal(0, await InheritingAsync(dcu.Model));

        AssertSucceeded(await SendAsync(dcu.ModelProfile, new UpdateDeviceModelProfileCommand(dcu.ModelProfile, Fid2Standard.StandardCode, null)));
        Assert.Equal(1, await InheritingAsync(dcu.Model));

        AssertSucceeded(await SendAsync(dcu.ModelProfile, new ClearDefaultKeyCommand(dcu.ModelProfile, DeviceKeyKind.Encryption)));
        AssertSucceeded(await SendAsync(dcu.ModelProfile, new SetDefaultPasswordCommand(dcu.ModelProfile, ModelPassword)));
        Assert.Equal(0, await InheritingAsync(dcu.Model));
    }

    private static void AssertSucceeded<T>(ErrorOr<T> result) =>
        Assert.False(result.IsError, result.IsError ? $"{result.FirstError.Code}: {result.FirstError.Description}" : string.Empty);

    private static void AssertStale<T>(ErrorOr<T> result)
    {
        Assert.True(result.IsError);
        Assert.True(VersionErrors.IsStale(result.FirstError), result.FirstError.Code);
    }

    private static void AssertRefused<T>(ErrorOr<T> result, string password)
    {
        Assert.True(result.IsError);
        Error error = Assert.Single(result.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(SetDevicePasswordCommand.Password), error.Code);
        Assert.Equal("Enter 1 to 32 characters: letters, digits, signs or spaces, in ASCII.", error.Description);

        if (password.Length > 0)
        {
            Assert.DoesNotContain(password, error.ToString(), StringComparison.Ordinal);
        }
    }

    /// <summary>A DCU with a name and no password, on a gateway model of DeviceManagement that follows the Goldcard standard.</summary>
    private async Task<Dcu> OpenDcuAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string marker = CatalogSeed.Marker();
        ManufacturerId manufacturer = await CatalogSeed.ManufacturerAsync(dispatcher, $"maker-{marker}");
        ErrorOr<AddDeviceModelCommandResponse> model = await dispatcher.SendAtManufacturerVersionAsync(
            manufacturer.Value, new AddDeviceModelCommand(manufacturer, new DeviceModelName($"dcu-{marker}"), DeviceKind.Gateway));
        AssertSucceeded(model);
        var modelProfile = new DeviceModelProfileId(await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model.Value.Id));
        AssertSucceeded(await SendAsync(modelProfile, new UpdateDeviceModelProfileCommand(modelProfile, GoldcardDcuStandard.StandardCode, null)));

        Guid device = await CatalogSeed.DeviceAsync(dispatcher, $"{marker}-dcu", new DeviceModelInternalId(model.Value.Id));
        DeviceProfileId profile = (await commands.WaitForLiveProfileAsync(device)).Id;
        await ChangeAsync(profile, dcu => dcu.Rename(new LogicalDeviceName($"GCED{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}")));

        return new Dcu(profile, device, modelProfile, model.Value.Id);
    }

    private async Task ChangeAsync(DeviceProfileId id, Action<DeviceProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        change((await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(id))!);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private Task<DeviceProfileQueryResponse> ReadAsync(DeviceProfileId id) => QueryAsync(new GetDeviceProfileByIdQueryCommand(id));

    private Task<DeviceModelProfileQueryResponse> ReadModelAsync(DeviceModelProfileId id) => QueryAsync(new GetDeviceModelProfileByIdQueryCommand(id));

    private async Task<int> InheritingAsync(Guid model)
        => (await QueryAsync(new GetDeviceModelProfileByModelIdQueryCommand(model))).InheritingDeviceCount;

    private async Task<TResponse> QueryAsync<TResponse>(IRequest<ErrorOr<TResponse>> query) => (await ReadVersionedAsync(query)).Value;

    private async Task<Versioned<TResponse>> ReadVersionedAsync<TResponse>(IRequest<ErrorOr<TResponse>> query)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<Versioned<TResponse>> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendVersionedAsync(query);
        AssertSucceeded(loaded);

        return loaded.Value;
    }

    // Each sent at the version its record has now, as the panel would hold it.
    private async Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(DeviceProfileId id, IRequest<ErrorOr<TResponse>> command)
        => await SendAtAsync(command, (await ReadVersionedAsync(new GetDeviceProfileByIdQueryCommand(id))).Version);

    private async Task<ErrorOr<Versioned<TResponse>>> SendAsync<TResponse>(DeviceModelProfileId id, IRequest<ErrorOr<TResponse>> command)
        => await SendAtAsync(command, (await ReadVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(id))).Version);

    private async Task<ErrorOr<Versioned<TResponse>>> SendAtAsync<TResponse>(IRequest<ErrorOr<TResponse>> command, RowVersion version)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendVersionedAsync(command, version);
    }

    private sealed record Dcu(DeviceProfileId Profile, Guid Device, DeviceModelProfileId ModelProfile, Guid Model);
}
