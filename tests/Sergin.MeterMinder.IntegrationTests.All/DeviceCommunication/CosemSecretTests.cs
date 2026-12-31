using System.Text;
using System.Text.Json;
using Dapper;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>A secret an operator sends leaves no trace in the database, whether it is sent or refused.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemSecretTests(SerginWebApiFactory<Program> factory)
{
    private const string PasswordSet = "goldcard.gprs-password.set";
    private const string PasswordObis = "0-0:96.50.30.255";
    private const string ValueField = nameof(WriteCosemObjectCommand.Value);

    // Of its own for each test: the database is shared, and a trace another test left must not count.
    private readonly string secret = "S3cret" + Guid.CreateVersion7().ToString("N")[^12..];

    private ICosemValueProtector Protector => factory.Services.GetRequiredService<ICosemValueProtector>();

    private string Json => JsonSerializer.Serialize(secret);

    [Fact]
    public async Task A_secret_write_leaves_no_secret_in_the_database()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(Write(Protector.Protect(Json), number, isProtected: true), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
        (string? value, bool isProtected) = await QueuedAsync(profile);
        Assert.True(isProtected);
        Assert.Equal($"<String Value=\"{secret}\" />", Protector.Unprotect(value!));
        await AssertNoTraceAsync();
    }

    [Fact]
    public async Task A_meter_list_leaves_no_secret_in_the_database()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        string list = JsonSerializer.Serialize(new[] { new { number = "175800006421", group = "6", type = "10", signIn = "1", secret } });

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new WriteCosemObjectCommand(Target, "goldcard.meters.set", null, Protector.Protect(list), number, ValueIsProtected: true), profile);

        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : null);
        (string? value, bool isProtected) = await QueuedAsync(profile);
        Assert.True(isProtected);
        Assert.Contains(Convert.ToHexString(Encoding.ASCII.GetBytes(secret)), Protector.Unprotect(value!), StringComparison.Ordinal);
        await AssertNoTraceAsync();
    }

    [Theory]
    [InlineData("wrong-name", nameof(WriteCosemObjectCommand.ConfirmedName))]
    [InlineData("in-clear", ValueField)]
    [InlineData("too-long", ValueField)]
    [InlineData("not-ours", ValueField)]
    public async Task A_refused_secret_write_leaves_no_secret(string how, string refusedOn)
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        WriteCosemObjectCommand command = how switch
        {
            "wrong-name" => Write(Protector.Protect(Json), "another", isProtected: true),
            "in-clear" => Write(Json, number, isProtected: false),
            "too-long" => Write(Protector.Protect(JsonSerializer.Serialize(secret + new string('x', 48))), number, isProtected: true),
            _ => Write(Json, number, isProtected: true),
        };

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(command, profile);

        Assert.True(started.IsError);
        Assert.Equal(refusedOn, started.FirstError.Code);
        Assert.DoesNotContain(secret, started.FirstError.Description, StringComparison.Ordinal);
        if (how == "in-clear")
        {
            Assert.Equal(DeviceProfileTexts.CosemValueMustBeProtected.Default, started.FirstError.Description);
        }

        await AssertNoTraceAsync();
    }

    [Fact]
    public async Task A_protected_value_is_refused_where_nothing_is_secret()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new WriteCosemObjectCommand(Target, "goldcard.apn.set", null, Protector.Protect(Json), number, ValueIsProtected: true), profile);

        Assert.True(started.IsError);
        Assert.Equal(ValueField, started.FirstError.Code);
    }

    [Theory]
    [InlineData(PasswordObis, true)]
    [InlineData("0.0.96.50.30.255", true)]
    [InlineData("0-0:96.50.25.255", false)]
    public async Task A_free_form_set_of_a_secret_attribute_is_refused(string obis, bool refused)
    {
        (Guid profile, _) = await new GoldcardCosemTests(factory).ReadyDcuAsync();

        ErrorOr<TaskRunStartedResponse> started = await StartAsync(
            new SendCosemRequestCommand(Target, CosemOperation.Set, 1, obis, 2, $"<String Value=\"{secret}\" />"), profile);

        Assert.Equal(refused, started.IsError);
        if (refused)
        {
            Assert.Equal(DeviceProfileTexts.CosemSecretFreeForm.Default, started.FirstError.Description);
            await AssertNoTraceAsync();
        }
    }

    // The history never carries what was sent; a protected value must not become the exception.
    [Fact]
    public async Task The_history_shows_nothing_of_a_protected_value()
    {
        (Guid profile, string number) = await new GoldcardCosemTests(factory).ReadyDcuAsync();
        await StartAsync(Write(Protector.Protect(Json), number, isProtected: true), profile);
        (string? value, _) = await QueuedAsync(profile);
        using IServiceScope circuit = factory.Services.CreateScope();

        ErrorOr<CosemRequestsResponse> history = await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetCosemRequestsQueryCommand(new DeviceProfileId(profile), null, 1));

        string shown = JsonSerializer.Serialize(Assert.Single(history.Value.Items));
        Assert.Contains(PasswordSet, shown, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, shown, StringComparison.Ordinal);
        Assert.DoesNotContain(value!, shown, StringComparison.Ordinal);
    }

    private static DeviceProfileId Target => new(Guid.Empty);

    private static WriteCosemObjectCommand Write(string value, string name, bool isProtected) =>
        new(Target, PasswordSet, null, value, name, isProtected);

    private async Task<ErrorOr<TaskRunStartedResponse>> StartAsync(ITaskCommand template, Guid profile)
    {
        using IServiceScope circuit = factory.Services.CreateScope();

        return await circuit.ServiceProvider.GetRequiredService<ISerginDispatcher>().StartTaskAsync(template, [new TaskTarget(profile)]);
    }

    private static async Task<(string? Value, bool IsProtected)> QueuedAsync(Guid profile)
    {
        await using NpgsqlConnection connection = await OpenAsync();
        for (int i = 0; i < 150; i++)
        {
            (string? Value, bool IsProtected)[] rows = [.. await connection.QueryAsync<(string?, bool)>(
                "SELECT value_xml, value_protected FROM dc.cosem_request WHERE device_profile_id = @Profile;", new { Profile = profile })];
            if (rows.Length > 0)
            {
                return Assert.Single(rows);
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("The request was never queued.");
    }

    /// <summary>Searches every text and JSON column of every <c>dc</c> table for the secret, its hex and its Base64.</summary>
    private async Task AssertNoTraceAsync()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(secret);
        string[] traces = [secret, Convert.ToHexString(bytes), Convert.ToBase64String(bytes)[..^4]];
        await using NpgsqlConnection connection = await OpenAsync();
        (string Table, string Column)[] columns = [.. await connection.QueryAsync<(string, string)>(
            """
            SELECT c.table_name, c.column_name FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = 'dc' AND c.data_type IN ('text', 'character varying', 'jsonb', 'json');
            """)];
        Assert.Contains(("cosem_request", "value_xml"), columns);
        Assert.Contains(columns, column => column.Table.StartsWith("task_run", StringComparison.Ordinal));

        foreach ((string table, string column) in columns)
        {
            foreach (string trace in traces)
            {
#pragma warning disable S2077 // Names from the catalog itself.
                int hits = await connection.ExecuteScalarAsync<int>(
                    $"""SELECT count(*)::int FROM dc."{table}" WHERE strpos(lower("{column}"::text), lower(@Trace)) > 0;""", new { Trace = trace });
#pragma warning restore S2077
                Assert.True(hits == 0, $"dc.{table}.{column} holds the secret.");
            }
        }
    }

    private static async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync();
        return connection;
    }
}
