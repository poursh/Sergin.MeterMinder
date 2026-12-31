using Microsoft.Extensions.Logging;
using Npgsql;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.Notifications;

/// <summary>
/// Listens on one Postgres channel over its own connection and passes each payload to <c>onPayload</c>. Npgsql delivers a
/// notification only while the connection waits, so the loop is one <c>WaitAsync</c> after another. After a failure it opens a
/// new connection after 1 s, 2 s, 5 s and then every 5 s. Notifications sent while it is down are lost, so listeners must also poll.
/// </summary>
internal sealed partial class PgChannelListener(string connectionString, string channel, Func<string, ValueTask> onPayload, ILogger logger)
{
    private static readonly TimeSpan[] Backoff = [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)];

    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int listens;

    /// <summary>Completes once the first <c>LISTEN</c> has run: a notification sent after it is heard.</summary>
    public Task Ready => ready.Task;

    /// <summary>How many times a connection reached <c>LISTEN</c>: it grows by one with each reconnect.</summary>
    public int Listens => Volatile.Read(ref listens);

    /// <summary>The name its connection carries in <c>pg_stat_activity</c>.</summary>
    internal static string ApplicationNameFor(string channel) => $"sergin-listen-{channel}";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            KeepAlive = 30,
            Pooling = false,
            ApplicationName = ApplicationNameFor(channel),
        };

        int failures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await ListenOnceAsync(builder.ConnectionString, () => failures = 0, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // Any failure of the link is handled the same way: log, wait, connect again.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                TimeSpan delay = Backoff[Math.Min(failures, Backoff.Length - 1)];
                failures++;
                LogReconnect(logger, exception, channel, delay.TotalSeconds);
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The listener for channel {Channel} lost its connection. Reconnecting in {DelaySeconds} s.")]
    private static partial void LogReconnect(ILogger logger, Exception exception, string channel, double delaySeconds);

    [LoggerMessage(Level = LogLevel.Error, Message = "The handler for a notification on channel {Channel} failed.")]
    private static partial void LogHandlerFailed(ILogger logger, Exception exception, string channel);

    private async Task ListenOnceAsync(string connectionStringToUse, Action onListening, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionStringToUse);
        connection.Notification += (_, e) => Dispatch(e.Payload);
        await connection.OpenAsync(cancellationToken);

        await using (NpgsqlCommand listen = connection.CreateCommand())
        {
            // A channel name is an identifier and cannot be a parameter; it is quoted as one.
#pragma warning disable CA2100, S2077 // The name is quoted, and it comes from code, never from a user.
            listen.CommandText = $"LISTEN \"{channel.Replace("\"", "\"\"", StringComparison.Ordinal)}\";";
#pragma warning restore CA2100, S2077
            await listen.ExecuteNonQueryAsync(cancellationToken);
        }

        onListening();
        Interlocked.Increment(ref listens);
        ready.TrySetResult();

        while (!cancellationToken.IsCancellationRequested)
        {
            await connection.WaitAsync(cancellationToken);
        }
    }

    private void Dispatch(string payload)
    {
        try
        {
            ValueTask pending = onPayload(payload);
            if (!pending.IsCompletedSuccessfully)
            {
                _ = ObserveAsync(pending);
            }
        }
#pragma warning disable CA1031 // A failing handler must not take the listener down.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogHandlerFailed(logger, exception, channel);
        }
    }

    private async Task ObserveAsync(ValueTask pending)
    {
        try
        {
            await pending;
        }
#pragma warning disable CA1031 // A failing handler must not take the listener down.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogHandlerFailed(logger, exception, channel);
        }
    }
}
