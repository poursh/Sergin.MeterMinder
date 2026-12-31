using System.Data.Common;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.Sync;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Starts Sync from Device Management the way the list's header action does (a collection task, one run in the caller's
/// scope) and waits until the run has ended, retries included.
/// </summary>
internal static class DeviceCommunicationSync
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>The ended run: its status, its one item's status and error code, and how many attempts the item took.</summary>
    internal sealed record Outcome(string RunStatus, string ItemStatus, string? ErrorCode, int Attempts)
    {
        public bool Succeeded => ItemStatus == "Succeeded";

        public string Describe() => $"run {RunStatus}, item {ItemStatus} ({ErrorCode ?? "no error"}) after {Attempts} attempt(s)";
    }

    /// <summary>Starts a run through <paramref name="dispatcher"/> and waits for it, reading it back through <paramref name="services"/>.</summary>
    public static async Task<Outcome> RunAsync(IServiceProvider services, ISerginDispatcher dispatcher)
    {
        ErrorOr<TaskRunStartedResponse> started = await dispatcher.StartTaskAsync(new SyncFromDeviceManagementCommand(), []);
        Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);

        (string status, IReadOnlyList<(string Status, string? ErrorCode)> items) =
            await TaskRunReader.WaitAsync(services, started.Value.Run, Timeout);
        (string itemStatus, string? code) = Assert.Single(items);

        return new Outcome(status, itemStatus, code, await AttemptsAsync(services, started.Value.Run.RunId));
    }

    /// <summary>Runs Sync and asserts the run succeeded.</summary>
    public static async Task<Outcome> RunSucceededAsync(IServiceProvider services, ISerginDispatcher dispatcher)
    {
        Outcome outcome = await RunAsync(services, dispatcher);
        Assert.True(outcome.Succeeded, outcome.Describe());
        return outcome;
    }

    private static async Task<int> AttemptsAsync(IServiceProvider services, Guid runId)
    {
        using IServiceScope scope = services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT attempts FROM dc.task_run_items WHERE run_id = @id";
        DbParameter parameter = command.CreateParameter();
        parameter.ParameterName = "id";
        parameter.Value = runId;
        command.Parameters.Add(parameter);

        return Convert.ToInt32(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
