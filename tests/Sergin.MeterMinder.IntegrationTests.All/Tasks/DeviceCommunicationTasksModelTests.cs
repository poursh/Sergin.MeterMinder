using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Data;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>The Connector, the second module to opt in (for Sync from Device Management): the four task tables live in <c>dc</c>.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceCommunicationTasksModelTests(SerginWebApiFactory<Program> factory)
{
    private static readonly string[] TaskTables = ["task_run_items", "task_runs", "task_schedule_targets", "task_schedules"];

    [Fact]
    public void CnModel_CarriesTheTaskTables_AndTheCollectionIndex()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        IModel model = Assert.IsAssignableFrom<DbContext>(scope.ServiceProvider.GetRequiredService<IDeviceCommunicationDbContext>()).Model;

        foreach ((Type type, string table) in new[]
        {
            (typeof(TaskSchedule), "task_schedules"),
            (typeof(TaskRun), "task_runs"),
            (typeof(TaskRunItem), "task_run_items"),
        })
        {
            IEntityType entity = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(type));
            Assert.Equal("dc", entity.GetSchema());
            Assert.Equal(table, entity.GetTableName());
        }

        IIndex collection = Assert.Single(
            model.FindEntityType(typeof(TaskRun))!.GetIndexes(), index => index.GetDatabaseName() == "ix_task_runs_collection_running");
        Assert.True(collection.IsUnique);
        Assert.Contains("'Collection'", collection.GetFilter(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CnSchema_HoldsTheTaskTables_AfterTheMigration()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT table_name FROM information_schema.tables
            WHERE table_schema = 'dc' AND table_name LIKE 'task\_%'
            ORDER BY table_name
            """;

        List<string> tables = [];
        await using DbDataReader reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        Assert.Equal(TaskTables, tables);
    }
}
