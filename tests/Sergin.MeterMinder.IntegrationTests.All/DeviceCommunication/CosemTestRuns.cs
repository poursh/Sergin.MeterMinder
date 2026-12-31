using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Writes the task run and run item a COSEM request points at, with raw SQL, until a test can start a real run. Both are
/// written already finished: a Running run with a Pending item would be found by every other test host's run recovery,
/// which scans all task schemas, and change the counts its tests assert. The store needs only the item row.
/// </summary>
internal static class CosemTestRuns
{
    /// <summary>Inserts a run and one item in it and returns the item's id.</summary>
    public static async Task<(Guid RunId, Guid ItemId)> CreateItemAsync(IServiceProvider services)
    {
        var runId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();

        using IServiceScope scope = services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            """
            INSERT INTO dc.task_runs
                (id, trigger, acting_user_id, scope_id, scope_path, command_name, arguments, target_kind, status, started_at_utc,
                 total, succeeded, failed, completed_at_utc)
            VALUES
                (@RunId, 'Manual', @UserId, @ScopeId, 'a'::ltree, 'dc.device-profile.read-cosem-object', '{}'::jsonb, 'Targets',
                 'Completed', now(), 1, 1, 0, now());

            INSERT INTO dc.task_run_items (id, run_id, status, attempts, last_activity_at_utc, completed_at_utc)
            VALUES (@ItemId, @RunId, 'Succeeded', 1, now(), now());
            """,
            new { RunId = runId, ItemId = itemId, UserId = Guid.CreateVersion7(), ScopeId = Guid.CreateVersion7() });

        return (runId, itemId);
    }
}
