using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Create;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Delete;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetList;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.GetOne;
using Sergin.MeterMinder.Connector.Application.Contracts.ConnectionSettingsAggregate.Commands.Update;
using Sergin.MeterMinder.Connector.Domain.ConnectionSettingsAggregate;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The Connector's connection settings through <see cref="ISerginDispatcher"/>, the way its generated pages send them:
/// every field round-trips, the name is unique among live records, the client system title is eight ASCII characters,
/// at most one live record is the default, and a delete is guarded by the record's version.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ConnectionSettingsTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Create_ThenGetOne_ReturnsTheSettings()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();

        ErrorOr<CreateConnectionSettingsCommandResponse> created = await dispatcher.SendAsync(new CreateConnectionSettingsCommand(
            new ConnectionSettingsName(name), new ClientSap(16), new ClientSystemTitle("SRG00001"), new SecurityPolicy(3),
            new TimeoutSeconds(45), new MaxPduSize(1024), IsDefault: false));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        ErrorOr<ConnectionSettingsQueryResponse> loaded =
            await dispatcher.SendAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(created.Value.Id)));

        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);
        Assert.Empty(loaded.Value.DeviceModelIds);
        Assert.Equal(
            new ConnectionSettingsQueryResponse(created.Value.Id, name, 16, "SRG00001", 3, 45, 1024, IsDefault: false, loaded.Value.DeviceModelIds),
            loaded.Value);
    }

    [Fact]
    public async Task Create_ADuplicateName_IsAValidationErrorOnName()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        string name = UniqueName();
        await CreateAsync(dispatcher, name);

        ErrorOr<CreateConnectionSettingsCommandResponse> again = await dispatcher.SendAsync(Command(name));

        Assert.True(again.IsError);
        Error error = Assert.Single(again.Errors);
        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(nameof(CreateConnectionSettingsCommand.Name), error.Code);
    }

    [Fact]
    public async Task Create_AClientSystemTitleNotEightAscii_IsAValidationErrorOnClientSystemTitle()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        foreach (string title in new[] { "SRG0001", "SRG000001", "SRG0000é" })
        {
            ErrorOr<CreateConnectionSettingsCommandResponse> created =
                await dispatcher.SendAsync(Command(UniqueName()) with { ClientSystemTitle = new ClientSystemTitle(title) });

            Assert.True(created.IsError, title);
            Error error = Assert.Single(created.Errors);
            Assert.Equal(ErrorType.Validation, error.Type);
            Assert.Equal(nameof(CreateConnectionSettingsCommand.ClientSystemTitle), error.Code);
        }
    }

    [Fact]
    public async Task Create_AsDefault_ClearsThePreviousDefault()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        Guid first = await CreateAsync(dispatcher, UniqueName(), isDefault: true);
        Guid second = await CreateAsync(dispatcher, UniqueName(), isDefault: true);

        GetConnectionSettingsListItem only = Assert.Single(await DefaultsAsync(dispatcher));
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

        ErrorOr<Versioned<ConnectionSettingsQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(other)));
        ErrorOr<Versioned<UpdateConnectionSettingsCommandResponse>> updated = await dispatcher.SendVersionedAsync(
            new UpdateConnectionSettingsCommand(
                new ConnectionSettingsId(other), new ConnectionSettingsName(name), new ClientSap(1), new ClientSystemTitle("SRG00002"),
                new SecurityPolicy(0), new TimeoutSeconds(30), new MaxPduSize(512), IsDefault: true),
            loaded.Value.Version);
        Assert.False(updated.IsError, updated.IsError ? updated.FirstError.Description : string.Empty);

        GetConnectionSettingsListItem only = Assert.Single(await DefaultsAsync(dispatcher));
        Assert.Equal(other, only.Id);
    }

    [Fact]
    public async Task Delete_WithoutVersion_Is428()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await CreateAsync(dispatcher, UniqueName());

        ErrorOr<DeleteConnectionSettingsCommandResponse> deleted =
            await dispatcher.SendAsync(new DeleteConnectionSettingsCommand(new ConnectionSettingsId(id)));

        Assert.Equal(VersionErrors.RequiredType, (int)deleted.FirstError.Type);
    }

    [Fact]
    public async Task Delete_AtTheCurrentVersion_HidesIt()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await CreateAsync(dispatcher, UniqueName());

        ErrorOr<Versioned<ConnectionSettingsQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(id)));
        ErrorOr<Versioned<DeleteConnectionSettingsCommandResponse>> deleted =
            await dispatcher.SendVersionedAsync(new DeleteConnectionSettingsCommand(new ConnectionSettingsId(id)), loaded.Value.Version);
        Assert.False(deleted.IsError, deleted.IsError ? deleted.FirstError.Description : string.Empty);

        ErrorOr<ConnectionSettingsQueryResponse> again =
            await dispatcher.SendAsync(new GetConnectionSettingsByIdQueryCommand(new ConnectionSettingsId(id)));
        Assert.Equal(ErrorType.NotFound, again.FirstError.Type);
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
        Assert.Equal("ex_connection_settings_one_default", error.ConstraintName);
    }

    private static async Task InsertDefaultAsync(DbConnection connection, DbTransaction transaction)
    {
        await using DbCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            INSERT INTO cn.connection_settings
                (id, name, client_sap, client_system_title, security_policy, response_timeout, max_pdu_size, is_default,
                 created_at_utc, created_by, row_version)
            VALUES (gen_random_uuid(), 'raw-' || gen_random_uuid(), 1, 'SRG00001', 3, 30, 1024, true, now(), gen_random_uuid(), gen_random_uuid());
            """;

        await command.ExecuteNonQueryAsync();
    }

    private static string UniqueName() => $"settings-{Guid.CreateVersion7()}";

    private static CreateConnectionSettingsCommand Command(string name, bool isDefault = false) => new(
        new ConnectionSettingsName(name), new ClientSap(1), new ClientSystemTitle("SRG00001"), new SecurityPolicy(3),
        new TimeoutSeconds(30), new MaxPduSize(1024), isDefault);

    private static async Task<Guid> CreateAsync(ISerginDispatcher dispatcher, string name, bool isDefault = false)
    {
        ErrorOr<CreateConnectionSettingsCommandResponse> created = await dispatcher.SendAsync(Command(name, isDefault));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    private static async Task<IReadOnlyCollection<GetConnectionSettingsListItem>> DefaultsAsync(ISerginDispatcher dispatcher)
    {
        ErrorOr<ListQueryResponse<GetConnectionSettingsListItem>> listed =
            await dispatcher.SendAsync(new GetConnectionSettingsListQueryCommand(Paggination.Create(1000, 1)));
        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);
        Assert.True(listed.Value.Total <= 1000);

        return [.. listed.Value.Data.Where(item => item.IsDefault)];
    }
}
