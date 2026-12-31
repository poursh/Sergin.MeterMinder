using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Delete;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connector's connection profiles through <see cref="ISerginDispatcher"/>, the way its generated pages send them:
/// every field round-trips, the name is unique among live records, the client system title is eight ASCII characters,
/// at most one live record is the default, and a delete is guarded by the record's version.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ConnectionProfileTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Create_ThenGetOne_ReturnsTheSettings()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();

        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionProfileCommand(
            new ConnectionProfileName(name), new ClientSap(16), new ClientSystemTitle("SRG00001"), new SecurityPolicy(3),
            new TimeoutSeconds(45), new MaxPduSize(1024), IsDefault: false));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        ErrorOr<ConnectionProfileQueryResponse> loaded =
            await dispatcher.SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(created.Value.Id)));

        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.Equal(
            new ConnectionProfileQueryResponse(created.Value.Id, name, 16, "SRG00001", 3, 45, 1024, IsDefault: false, MaxParallelAssociations: 1),
            loaded.Value);
    }

    [Fact]
    public async Task Limit_defaults_to_1_and_accepts_16()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        Guid id = await CreateAsync(dispatcher, name);

        Versioned<ConnectionProfileQueryResponse> created = await LoadAsync(dispatcher, id);
        Assert.Equal(1, created.Value.MaxParallelAssociations);

        ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated =
            await dispatcher.SendVersionedAsync(Update(id, name, MaxParallelAssociations.Max), created.Version);
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);
        Assert.Equal(16, (await LoadAsync(dispatcher, id)).Value.MaxParallelAssociations);

        ErrorOr<CreateConnectionProfileCommandResponse> highest =
            await dispatcher.SendAsync(Command(UniqueName()) with { MaxParallelAssociations = 16 });
        Assert.False(highest.IsError, highest.IsError ? highest.FirstError.Description : string.Empty);
        Assert.Equal(16, (await LoadAsync(dispatcher, highest.Value.Id)).Value.MaxParallelAssociations);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(17)]
    public async Task Limit_0_and_17_are_refused(int limit)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        Guid id = await CreateAsync(dispatcher, name);

        ErrorOr<CreateConnectionProfileCommandResponse> created =
            await dispatcher.SendAsync(Command(UniqueName()) with { MaxParallelAssociations = limit });
        ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated =
            await dispatcher.SendVersionedAsync(Update(id, name, limit), (await LoadAsync(dispatcher, id)).Version);

        foreach (Error error in new[] { Assert.Single(created.ErrorsOrEmptyList), Assert.Single(updated.ErrorsOrEmptyList) })
        {
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(CreateConnectionProfileCommand.MaxParallelAssociations), error.Code);
        }
    }

    // A client from before the limit existed changes the name and says nothing of the limit.
    [Fact]
    public async Task Update_without_a_limit_keeps_the_stored_one()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<CreateConnectionProfileCommandResponse> created =
            await dispatcher.SendAsync(Command(UniqueName()) with { MaxParallelAssociations = 8 });
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        string renamed = UniqueName();

        ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated = await dispatcher.SendVersionedAsync(
            Update(created.Value.Id, renamed, limit: null), (await LoadAsync(dispatcher, created.Value.Id)).Version);

        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);
        ConnectionProfileQueryResponse stored = (await LoadAsync(dispatcher, created.Value.Id)).Value;
        Assert.Equal((renamed, 8), (stored.Name, stored.MaxParallelAssociations));
    }

    [Fact]
    public async Task Time_zone_is_stored_trimmed_changed_and_cleared()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        ErrorOr<CreateConnectionProfileCommandResponse> created =
            await dispatcher.SendAsync(Command(name) with { ClockTimeZone = " Asia/Tehran " });
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);
        Guid id = created.Value.Id;

        var stored = new List<string?> { (await LoadAsync(dispatcher, id)).Value.ClockTimeZone };
        foreach (string? zone in new[] { "Europe/Berlin", null, "UTC", "  " })
        {
            ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated = await dispatcher.SendVersionedAsync(
                Update(id, name, limit: null) with { ClockTimeZone = zone }, (await LoadAsync(dispatcher, id)).Version);
            Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);
            stored.Add((await LoadAsync(dispatcher, id)).Value.ClockTimeZone);
        }

        Assert.Equal(["Asia/Tehran", "Europe/Berlin", null, "UTC", null], stored);
    }

    [Theory]
    [InlineData("Asia/Teheran")]
    [InlineData("+03:30")]
    public async Task Time_zone_nobody_knows_is_refused(string zone)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        Guid id = await CreateAsync(dispatcher, name);

        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(Command(UniqueName()) with { ClockTimeZone = zone });
        ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated = await dispatcher.SendVersionedAsync(
            Update(id, name, limit: null) with { ClockTimeZone = zone }, (await LoadAsync(dispatcher, id)).Version);

        foreach (Error error in new[] { Assert.Single(created.ErrorsOrEmptyList), Assert.Single(updated.ErrorsOrEmptyList) })
        {
            Assert.Equal((ErrorType.Validation, nameof(CreateConnectionProfileCommand.ClockTimeZone)), (error.Type, error.Code));
            Assert.Equal("There is no time zone with this id. Enter one such as Asia/Tehran.", error.Description);
        }
    }

    // A record from before the limit existed, or written without naming it, serves one meter at a time.
    [Fact]
    public async Task Limit_of_a_row_written_without_one_is_1()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync();
        await InsertDefaultAsync(connection, transaction);

        await using DbCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT max_parallel_associations FROM dc.connection_profile WHERE name LIKE 'raw-%';";

        Assert.Equal(1, await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Create_ADuplicateName_IsAValidationErrorOnName()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        await CreateAsync(dispatcher, name);

        ErrorOr<CreateConnectionProfileCommandResponse> again = await dispatcher.SendAsync(Command(name));

        Assert.True(again.IsError);
        Error error = Assert.Single(again.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(CreateConnectionProfileCommand.Name), error.Code);
    }

    [Fact]
    public async Task Create_AClientSystemTitleNotEightAscii_IsAValidationErrorOnClientSystemTitle()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        foreach (string title in new[] { "SRG0001", "SRG000001", "SRG0000é" })
        {
            ErrorOr<CreateConnectionProfileCommandResponse> created =
                await dispatcher.SendAsync(Command(UniqueName()) with { ClientSystemTitle = new ClientSystemTitle(title) });

            Assert.True(created.IsError, title);
            Error error = Assert.Single(created.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(CreateConnectionProfileCommand.ClientSystemTitle), error.Code);
        }
    }

    [Fact]
    public async Task Create_AsDefault_ClearsThePreviousDefault()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        Guid first = await CreateAsync(dispatcher, UniqueName(), isDefault: true);
        Guid second = await CreateAsync(dispatcher, UniqueName(), isDefault: true);

        GetConnectionProfileListItem only = Assert.Single(await DefaultsAsync(dispatcher));
        Assert.Equal(second, only.Id);
        Assert.NotEqual(first, only.Id);
    }

    [Fact]
    public async Task Update_AsDefault_ClearsThePreviousDefault()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await CreateAsync(dispatcher, UniqueName(), isDefault: true);
        string name = UniqueName();
        Guid other = await CreateAsync(dispatcher, name);

        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(other)));
        ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated = await dispatcher.SendVersionedAsync(
            new UpdateConnectionProfileCommand(
                new ConnectionProfileId(other), new ConnectionProfileName(name), new ClientSap(1), new ClientSystemTitle("SRG00002"),
                new SecurityPolicy(0), new TimeoutSeconds(30), new MaxPduSize(512), IsDefault: true),
            loaded.Value.Version);
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        GetConnectionProfileListItem only = Assert.Single(await DefaultsAsync(dispatcher));
        Assert.Equal(other, only.Id);
    }

    [Fact]
    public async Task Delete_WithoutVersion_Is428()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await CreateAsync(dispatcher, UniqueName());

        ErrorOr<DeleteConnectionProfileCommandResponse> deleted =
            await dispatcher.SendAsync(new DeleteConnectionProfileCommand(new ConnectionProfileId(id)));

        Assert.Equal(VersionErrors.RequiredType, (int)deleted.FirstError.Type);
    }

    [Fact]
    public async Task Delete_AtTheCurrentVersion_HidesIt()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await CreateAsync(dispatcher, UniqueName());

        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> deleted =
            await dispatcher.SendVersionedAsync(new DeleteConnectionProfileCommand(new ConnectionProfileId(id)), loaded.Value.Version);
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        ErrorOr<ConnectionProfileQueryResponse> again =
            await dispatcher.SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        Assert.Equal(ErrorType.NotFound, again.FirstError.Type);
    }

    [Fact]
    public async Task Delete_RefusedWhileAModelProfileUsesIt()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await CreateAsync(dispatcher, UniqueName());
        var modelProfile = DeviceModelProfile.Open(new DeviceModelReference(Guid.CreateVersion7()));
        modelProfile.Update(DeviceStandardCode.Generic, new ConnectionProfileId(id));
        scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(modelProfile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> deleted =
            await dispatcher.SendVersionedAsync(new DeleteConnectionProfileCommand(new ConnectionProfileId(id)), loaded.Value.Version);

        Assert.True(deleted.IsError);
        Error error = Assert.Single(deleted.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(DeleteConnectionProfileCommand.Id), error.Code);
        Assert.Contains(ConnectionProfileTexts.InUse.Default, error.Description, StringComparison.Ordinal);
        Assert.False((await dispatcher.SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)))).IsError);
    }

    // A device profile that names no connection profile, on a model whose profile names none either (or with no model
    // profile at all), takes the default record: the default cannot go, nor stop being the default, while one does.
    [Fact]
    public async Task Delete_TheDefaultWhileADeviceInheritsIt_IsRefused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid? previous = await DefaultIdAsync(scope);
        Guid id = await CreateAsync(dispatcher, UniqueName(), isDefault: true);

        try
        {
            await OpenInheritingDeviceAsync();

            ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
                await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
            ErrorOr<Versioned<DeleteConnectionProfileCommandResponse>> deleted =
                await dispatcher.SendVersionedAsync(new DeleteConnectionProfileCommand(new ConnectionProfileId(id)), loaded.Value.Version);

            Assert.True(deleted.IsError);
            Error error = Assert.Single(deleted.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(DeleteConnectionProfileCommand.Id), error.Code);
            Assert.Contains(ConnectionProfileTexts.DefaultInherited.Default, error.Description, StringComparison.Ordinal);
            Assert.False((await dispatcher.SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)))).IsError);
        }
        finally
        {
            await RestoreDefaultAsync(previous, id);
        }
    }

    [Fact]
    public async Task Update_ClearingTheDefaultWhileADeviceInheritsIt_IsRefused()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid? previous = await DefaultIdAsync(scope);
        string name = UniqueName();
        Guid id = await CreateAsync(dispatcher, name, isDefault: true);

        try
        {
            await OpenInheritingDeviceAsync();

            ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
                await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
            ErrorOr<Versioned<UpdateConnectionProfileCommandResponse>> updated = await dispatcher.SendVersionedAsync(
                new UpdateConnectionProfileCommand(
                    new ConnectionProfileId(id), new ConnectionProfileName(name), new ClientSap(1), new ClientSystemTitle("SRG00001"),
                    new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false),
                loaded.Value.Version);

            Assert.True(updated.IsError);
            Error error = Assert.Single(updated.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(UpdateConnectionProfileCommand.IsDefault), error.Code);
            Assert.Contains(ConnectionProfileTexts.DefaultInherited.Default, error.Description, StringComparison.Ordinal);
            Assert.Equal(id, Assert.Single(await DefaultsAsync(dispatcher)).Id);
        }
        finally
        {
            await RestoreDefaultAsync(previous, id);
        }
    }

    // The one-default rule lives only in InitialCreate's hand-written SQL, outside the EF model, so a regenerated
    // migration would drop it silently: this pins it. Two live defaults in one transaction are accepted statement by
    // statement and refused at commit, which is what makes the constraint deferred.
    [Fact]
    public async Task TwoLiveDefaults_AreRefusedAtCommit_ByTheDeferredExclusionConstraint()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbTransaction transaction = await connection.BeginTransactionAsync();

        await InsertDefaultAsync(connection, transaction);
        await InsertDefaultAsync(connection, transaction);

        PostgresException error = await Assert.ThrowsAsync<PostgresException>(() => transaction.CommitAsync());

        Assert.Equal(PostgresErrorCodes.ExclusionViolation, error.SqlState);
        Assert.Equal("ex_connection_profile_one_default", error.ConstraintName);
    }

    private static async Task InsertDefaultAsync(DbConnection connection, DbTransaction transaction)
    {
        await using DbCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO dc.connection_profile
                (id, name, client_sap, client_system_title, security_policy, response_timeout, max_pdu_size, is_default,
                 created_at_utc, created_by, row_version)
            VALUES (gen_random_uuid(), 'raw-' || gen_random_uuid(), 1, 'SRG00001', 3, 30, 1024, true, now(), gen_random_uuid(), gen_random_uuid());
            """;

        await command.ExecuteNonQueryAsync();
    }

    private async Task OpenInheritingDeviceAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        var profile = DeviceProfile.Open(
            new DeviceReference(Guid.CreateVersion7()), new DeviceModelReference(Guid.CreateVersion7()), name: null);
        scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private static async Task<Guid?> DefaultIdAsync(IServiceScope scope)
        => (await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().GetDefaultAsync())?.Id.Value;

    // Makes the record that was the default before the test the default again (which clears the test's own), then retires
    // the test's record, whatever the test left.
    private async Task RestoreDefaultAsync(Guid? previous, Guid created)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IConnectionProfileRepository repository = scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>();

        if (previous is { } id && await repository.GetAsync(new ConnectionProfileId(id)) is { } restored)
        {
            restored.MarkDefault();
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();

            if (await repository.GetAsync(new ConnectionProfileId(created)) is { } own)
            {
                repository.Remove(own);
                await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
            }
        }
    }

    private static string UniqueName() => $"profile-{Guid.CreateVersion7()}";

    private static CreateConnectionProfileCommand Command(string name, bool isDefault = false) => new(
        new ConnectionProfileName(name), new ClientSap(1), new ClientSystemTitle("SRG00001"), new SecurityPolicy(3),
        new TimeoutSeconds(30), new MaxPduSize(1024), isDefault);

    private static UpdateConnectionProfileCommand Update(Guid id, string name, int? limit) => new(
        new ConnectionProfileId(id), new ConnectionProfileName(name), new ClientSap(1), new ClientSystemTitle("SRG00001"),
        new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false, limit);

    private static async Task<Versioned<ConnectionProfileQueryResponse>> LoadAsync(ISerginDispatcher dispatcher, Guid id)
    {
        ErrorOr<Versioned<ConnectionProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return loaded.Value;
    }

    private static async Task<Guid> CreateAsync(ISerginDispatcher dispatcher, string name, bool isDefault = false)
    {
        ErrorOr<CreateConnectionProfileCommandResponse> created = await dispatcher.SendAsync(Command(name, isDefault));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    private static async Task<IReadOnlyCollection<GetConnectionProfileListItem>> DefaultsAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<ListQueryResponse<GetConnectionProfileListItem>> listed =
            await dispatcher.SendAsync(new GetConnectionProfileListQueryCommand(Paggination.Create(1000, 1)));
        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);
        Assert.True(listed.Value.Total <= 1000);

        return [.. listed.Value.Data.Where(item => item.IsDefault)];
    }
}
