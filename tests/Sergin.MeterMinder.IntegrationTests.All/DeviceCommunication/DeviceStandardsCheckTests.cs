using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Classes;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The start check of the device standards: each on a database of its own.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceStandardsCheckTests(SerginWebApiFactory<Program> factory)
{
    private const string Table =
        "CREATE SCHEMA dc; CREATE TABLE dc.device_model_profile (id uuid PRIMARY KEY DEFAULT gen_random_uuid(), standard text NOT NULL, deleted_at_utc timestamptz);";

    [Fact]
    public void The_ui_host_runs_the_check_once()
        => Assert.Single(factory.Services.GetServices<IHostedService>().OfType<DeviceStandardsCheck>());

    [Fact]
    public async Task Known_standards_pass()
    {
        string database = await DatabaseAsync(
            "standards_known", Table, "INSERT INTO dc.device_model_profile(standard) VALUES ('generic'), ('fid2'), ('goldcard-dcu');");

        Assert.Empty(await StartAsync(database, TestStandards.Registry));
    }

    [Fact]
    public async Task Unknown_stored_standards_stop_start_naming_them()
    {
        string database = await DatabaseAsync(
            "standards_unknown", Table, "INSERT INTO dc.device_model_profile(standard) VALUES ('zeta'), ('fid2'), ('acme'), ('zeta');");

        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(database, TestStandards.Registry));

        Assert.Equal(
            "Device models use device standards that this host does not load: acme, zeta. Add their integrations to DeviceCommunicationIntegrations.",
            failure.Message);
    }

    [Fact]
    public async Task Badly_formed_stored_standard_is_named_too()
    {
        string database = await DatabaseAsync("standards_malformed", Table, "INSERT INTO dc.device_model_profile(standard) VALUES ('Not A Code');");

        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(database, TestStandards.Registry));

        Assert.Contains("Not A Code", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleted_profiles_do_not_count()
    {
        string database = await DatabaseAsync(
            "standards_deleted", Table, "INSERT INTO dc.device_model_profile(standard, deleted_at_utc) VALUES ('acme', now());");

        Assert.Empty(await StartAsync(database, TestStandards.Registry));
    }

    [Fact]
    public async Task Missing_name_stops_start_naming_the_code()
    {
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => StartAsync(Unreachable(), new DeviceStandardRegistry([new Worded(name: "device-communication.device-standards.nameless")])));

        Assert.Contains("'worded'", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("device-communication.device-standards.undeclared", null)]
    [InlineData(null, "device-communication.device-standards.undeclared")]
    public async Task Undeclared_help_text_stops_start_naming_the_code_and_the_key(string? description, string? logicalNameHint)
    {
        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => StartAsync(Unreachable(), new DeviceStandardRegistry([new Worded(description: description, logicalNameHint: logicalNameHint)])));

        Assert.Contains("'worded'", failure.Message, StringComparison.Ordinal);
        Assert.Contains("'device-communication.device-standards.undeclared'", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("object")]
    [InlineData("label")]
    [InlineData("confirm")]
    [InlineData("method")]
    [InlineData("class")]
    [InlineData("field")]
    [InlineData("choice")]
    [InlineData("other")]
    [InlineData("keyed")]
    [InlineData("entry-shape")]
    public async Task An_undeclared_object_text_stops_start(string where)
    {
        const string key = "nope";
        string known = DeviceStandardRegistry.Generic.NameKey;
        CosemShape Shape(string part) => new CosemList(new CosemStructure(
        [
            new("a", part == "field" ? key : known, new CosemScalar("enum", Choices: [new(0, part == "choice" ? key : known)], OtherKey: part == "other" ? key : known)),
            new("b", known, new CosemDependent("a", new Dictionary<long, CosemShape>
            {
                [0] = new CosemKeyed([new(0, part == "keyed" ? key : known, new CosemScalar("octet-string"), true)]),
            })),
        ]));
        var cosemObject = new CosemObjectDefinition("own", 1, 0, "0-0:96.1.0.255", NameKey: where == "object" ? key : null,
            Attributes: [new CosemAttributeDefinition(2, "value", "array", false, Shape: Shape(where))],
            Methods: [new CosemMethodDefinition(1, "own", HelpKey: where == "method" ? key : null)]);
        var entry = new CosemCatalogEntry("own.get", 1, "0-0:96.1.0.255", CosemOperation.Get, 2, CosemValueKind.None, false,
            LabelKey: where == "label" ? key : null, ConfirmKey: where == "confirm" ? key : null,
            Shape: Shape(where == "entry-shape" ? "field" : "none"));
        var standard = new Worded(objects: [cosemObject], entries: [entry], classKey: where == "class" ? key : null);

        InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => StartAsync(Unreachable(), new DeviceStandardRegistry([standard])));

        Assert.Contains($"'{key}'", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Standard_without_help_texts_passes()
        => Assert.Equal(LogLevel.Warning, Assert.Single(await StartAsync(Unreachable(), new DeviceStandardRegistry([new Worded()]))));

    [Fact]
    public async Task Missing_table_is_a_warning()
        => Assert.Equal(LogLevel.Warning, Assert.Single(await StartAsync(await DatabaseAsync("standards_no_table"), TestStandards.Registry)));

    [Fact]
    public async Task Unreachable_database_is_a_warning()
        => Assert.Equal(LogLevel.Warning, Assert.Single(await StartAsync(Unreachable(), TestStandards.Registry)));

    private static string Unreachable() => "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2;Pooling=false";

    /// <summary>Starts the check on a database, and returns the level of each line it logged.</summary>
    private async Task<IReadOnlyList<LogLevel>> StartAsync(string connectionString, DeviceStandardRegistry standards)
    {
        await using ServiceProvider services = new ServiceCollection()
            .AddScoped<IDbConnectionFactory>(_ => new TestDatabase(connectionString))
            .BuildServiceProvider(validateScopes: true);
        var log = new LevelLog();

        await new DeviceStandardsCheck(
            standards, factory.Services.GetRequiredService<TextCatalog>(), services.GetRequiredService<IServiceScopeFactory>(), log)
            .StartAsync(CancellationToken.None);

        return log.Levels;
    }

    /// <summary>Makes <paramref name="name"/> anew with <paramref name="statements"/>, and returns its connection string.</summary>
    private async Task<string> DatabaseAsync(string name, params string[] statements)
    {
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            using DbConnection server = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
            await ExecuteAsync(server, $"DROP DATABASE IF EXISTS {name};", $"CREATE DATABASE {name};");
        }

        string connectionString = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"))
        {
            Database = name,
            Pooling = false,
        }.ConnectionString;
        using DbConnection connection = await new TestDatabase(connectionString).CreateConnectionAsync();
        await ExecuteAsync(connection, statements);

        return connectionString;
    }

    private static async Task ExecuteAsync(DbConnection connection, params string[] statements)
    {
        foreach (string statement in statements)
        {
            await using DbCommand command = connection.CreateCommand();
#pragma warning disable CA2100 // Constant statements: CREATE DATABASE takes no parameter.
            command.CommandText = statement;
#pragma warning restore CA2100
            await command.ExecuteNonQueryAsync();
        }
    }

    private sealed class TestDatabase(string connectionString) : IDbConnectionFactory
    {
        public async ValueTask<DbConnection> CreateConnectionAsync()
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            return connection;
        }
    }

    private sealed class LevelLog : ILogger<DeviceStandardsCheck>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Levels.Add(logLevel);
    }

    /// <summary>A standard with the text keys a test gives it; its name is Generic's unless given.</summary>
    private sealed class Worded(
        string? name = null, string? description = null, string? logicalNameHint = null, CosemObjectDefinition[]? objects = null,
        CosemCatalogEntry[]? entries = null, string? classKey = null) : IDeviceStandard
    {
        public DeviceStandardCode Code { get; } = new("worded");

        public string NameKey { get; } = name ?? DeviceStandardRegistry.Generic.NameKey;

        public string? DescriptionKey { get; } = description;

        public string? LogicalNameHintKey { get; } = logicalNameHint;

        public CosemCatalog Catalog { get; } = new(entries ?? []);

        public CosemObjectList Objects { get; } = new(objects ?? []);

        public IReadOnlyDictionary<ushort, string> ClassNameKeys { get; } =
            classKey is null ? new Dictionary<ushort, string>() : new Dictionary<ushort, string> { [49] = classKey };

        public string FirmwareObis => DeviceStandardRegistry.Generic.FirmwareObis;

        public DeviceSignIn SignIn => DeviceSignIn.Keys;

        public bool ForGatewaysOnly => false;

        public bool DerivesSystemTitle => false;

        public ErrorOr<LogicalDeviceName> ValidateName(string value) => DeviceStandardRegistry.Generic.ValidateName(value);

        public ErrorOr<SystemTitle> SystemTitleFor(LogicalDeviceName name, SystemTitle? entered)
            => DeviceStandardRegistry.Generic.SystemTitleFor(name, entered);

        public LogicalDeviceName? NameFromDeviceId(string deviceIdText) => null;
    }
}
