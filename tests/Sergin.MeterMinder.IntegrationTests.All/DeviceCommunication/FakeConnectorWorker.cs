using Dapper;
using Npgsql;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// Plays the Connector for one device profile: every 100 ms it claims the profile's pending COSEM requests with raw SQL and
/// answers each with a scripted outcome, the way <c>CosemRequestWorker</c> writes one (conditional on <c>claimed</c>, with
/// <c>pg_notify('dc_cosem_result', id)</c> in the same transaction unless told not to notify). It touches only its own
/// profile's rows, since the shared host runs other tests at the same time. Dispose it to stop.
/// </summary>
internal sealed class FakeConnectorWorker : IAsyncDisposable
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private readonly Guid profile;
    private readonly Outcome outcome;
    private readonly string? resultCode;
    private readonly bool notify;
    private readonly TimeSpan answerAfter;
    private readonly bool stampClaim;
    private readonly SemaphoreSlim? answers;
    private readonly Func<int, string>? results;
    private readonly CancellationTokenSource stop = new();
    private readonly Task loop;
    private int claims;

    private FakeConnectorWorker(
        Guid profile, Outcome outcome, string? resultCode, bool notify, TimeSpan answerAfter = default, bool stampClaim = true,
        SemaphoreSlim? answers = null, Func<int, string>? results = null)
    {
        this.answers = answers;
        this.results = results;
        this.profile = profile;
        this.outcome = outcome;
        this.resultCode = resultCode;
        this.notify = notify;
        this.answerAfter = answerAfter;
        this.stampClaim = stampClaim;
        loop = Task.Run(RunAsync, stop.Token);
    }

    private enum Outcome
    {
        Succeed,
        DeviceError,
        NeverAnswer,
    }

    /// <summary>How many requests it claimed.</summary>
    public int Claims => Volatile.Read(ref claims);

    /// <summary>Answers every request with a success; <paramref name="notify"/> false writes it without <c>pg_notify</c>.</summary>
    public static FakeConnectorWorker Succeeding(Guid profile, bool notify = true) => new(profile, Outcome.Succeed, null, notify);

    /// <summary>Answers every request with a success whose value <paramref name="results"/> gives for the request's attribute index.</summary>
    public static FakeConnectorWorker Answering(Guid profile, Func<int, string> results) =>
        new(profile, Outcome.Succeed, null, notify: true, results: results);

    /// <summary>Answers every request with the meter's error <paramref name="resultCode"/>.</summary>
    public static FakeConnectorWorker Refusing(Guid profile, string resultCode) => new(profile, Outcome.DeviceError, resultCode, notify: true);

    /// <summary>Claims every request and answers it with a success <paramref name="answerAfter"/> later.</summary>
    public static FakeConnectorWorker Slow(Guid profile, TimeSpan answerAfter) => new(profile, Outcome.Succeed, null, notify: true, answerAfter);

    /// <summary>Claims every request and answers it with a success only when <paramref name="answers"/> has a permit for it: each Release lets one answer go.</summary>
    public static FakeConnectorWorker Gated(Guid profile, SemaphoreSlim answers, Func<int, string>? results = null) =>
        new(profile, Outcome.Succeed, null, notify: true, answers: answers, results: results);

    /// <summary>Claims every request and never answers; <paramref name="stampClaim"/> false leaves <c>claimed_at_utc</c> null.</summary>
    public static FakeConnectorWorker Silent(Guid profile, bool stampClaim = true)
        => new(profile, Outcome.NeverAnswer, null, notify: true, stampClaim: stampClaim);

    public async ValueTask DisposeAsync()
    {
        await stop.CancelAsync();

        try
        {
            await loop;
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }

        stop.Dispose();
    }

    private async Task RunAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            await TickAsync(stop.Token);
            await Task.Delay(Interval, stop.Token);
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"));
        await connection.OpenAsync(cancellationToken);

        IEnumerable<(Guid Id, int Index)> claimed = await connection.QueryAsync<(Guid Id, int Index)>(new CommandDefinition(
            """
            UPDATE dc.cosem_request
            SET status = 'claimed', claimed_at_utc = CASE WHEN @Stamp THEN now() END, claimed_by = 'fake'
            WHERE device_profile_id = @Profile AND status = 'pending'
            RETURNING id, "index";
            """,
            new { Profile = profile, Stamp = stampClaim },
            cancellationToken: cancellationToken));

        foreach ((Guid id, int index) in claimed)
        {
            Interlocked.Increment(ref claims);

            if (outcome == Outcome.NeverAnswer)
            {
                continue;
            }

            if (answers is not null)
            {
                await answers.WaitAsync(cancellationToken);
            }

            if (answerAfter > TimeSpan.Zero)
            {
                await Task.Delay(answerAfter, cancellationToken);
            }

            await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE dc.cosem_request
                SET status = @Status, result_code = @ResultCode, result_xml = @ResultXml, completed_at_utc = now()
                WHERE id = @Id AND status = 'claimed';
                """,
                new
                {
                    Id = id,
                    Status = outcome == Outcome.Succeed ? "succeeded" : "failed",
                    // As the real worker writes it: no result code on success, and the bare data element.
                    ResultCode = outcome == Outcome.Succeed ? null : resultCode,
                    ResultXml = outcome == Outcome.Succeed ? results?.Invoke(index) ?? "<OctetString Value=\"00\" />" : null,
                },
                transaction,
                cancellationToken: cancellationToken));

            if (notify)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "SELECT pg_notify('dc_cosem_result', @Payload);",
                    new { Payload = id.ToString() },
                    transaction,
                    cancellationToken: cancellationToken));
            }

            await transaction.CommitAsync(cancellationToken);
        }
    }
}
