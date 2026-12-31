using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

/// <summary>
/// The first thing the listener does at start: the Connector host never migrates (Hosts.All applies the <c>dc</c> migrations),
/// so a database that lacks them stops start here with what to do, rather than failing on the first meter that dials in.
/// It looks for the password column of <c>dc.device_profile</c>, which every read of a profile needs,
/// and for the protected mark of <c>dc.cosem_request</c>, which every claim needs.
/// With <see cref="ConnectorListenerOptions.SchemaWaitSeconds"/> above zero it first waits that long for the migrations,
/// for a launch that starts both hosts at once and restarts neither (Visual Studio's Compose launch under the debugger).
/// The connection factory is scoped, so each probe opens a scope of its own.
/// </summary>
internal sealed class ConnectorSchemaCheck(IServiceScopeFactory scopes, IOptions<ConnectorListenerOptions> options) : IHostedService
{
    internal const string MissingMessage =
        "The dc schema is missing or out of date: start Hosts.All in Development once, or apply the Device Communication migrations.";

    private static readonly TimeSpan pollInterval = TimeSpan.FromSeconds(2);

    public Task StartAsync(CancellationToken cancellationToken) =>
        WaitForSchemaAsync(IsPresentAsync, TimeSpan.FromSeconds(options.Value.SchemaWaitSeconds), pollInterval, cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Probes until the schema is there or <paramref name="wait"/> has passed, then fails with <see cref="MissingMessage"/>.
    /// A database error during the wait (the database not created yet, the server not up yet) counts as not yet; one at
    /// the end is rethrown, since it says more than the missing-schema message would.
    /// </summary>
    internal static async Task WaitForSchemaAsync(
        Func<CancellationToken, Task<bool>> isPresent,
        TimeSpan wait,
        TimeSpan poll,
        CancellationToken cancellationToken)
    {
        DateTime deadline = DateTime.UtcNow + wait;

        while (true)
        {
            bool lastProbe;

            try
            {
                lastProbe = DateTime.UtcNow >= deadline;

                if (await isPresent(cancellationToken))
                {
                    return;
                }
            }
            catch (DbException) when (DateTime.UtcNow < deadline)
            {
                lastProbe = false;
            }

            if (lastProbe)
            {
                throw new InvalidOperationException(MissingMessage);
            }

            await Task.Delay(poll, cancellationToken);
        }
    }

    private async Task<bool> IsPresentAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT EXISTS (
                SELECT 1 FROM pg_attribute
                WHERE attrelid = to_regclass('dc.device_profile') AND attname = 'password' AND NOT attisdropped)
               AND EXISTS (
                SELECT 1 FROM pg_attribute
                WHERE attrelid = to_regclass('dc.cosem_request') AND attname = 'value_protected' AND NOT attisdropped);
            """;

        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }
}
