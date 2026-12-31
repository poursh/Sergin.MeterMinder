using System.Data.Common;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

/// <summary>
/// The schema check waits for Hosts.All to apply the dc migrations when told to: a debugger launch (Visual Studio's
/// Compose launch) starts both hosts at once and restarts neither, so a check that failed at once would stop the
/// Connector on every fresh database. With no wait it fails at once, as before.
/// </summary>
public class ConnectorSchemaWaitTests
{
    private static readonly TimeSpan poll = TimeSpan.FromMilliseconds(5);

    [Fact]
    public async Task NoWait_SchemaMissing_FailsAtOnceNamingWhatToDo()
    {
        int probes = 0;

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ConnectorSchemaCheck.WaitForSchemaAsync(_ => { probes++; return Task.FromResult(false); }, TimeSpan.Zero, poll, CancellationToken.None));

        Assert.Equal(ConnectorSchemaCheck.MissingMessage, error.Message);
        Assert.Equal(1, probes);
    }

    [Fact]
    public async Task Wait_SchemaAppearsDuringTheWait_Starts()
    {
        int probes = 0;

        await ConnectorSchemaCheck.WaitForSchemaAsync(_ => Task.FromResult(++probes == 3), TimeSpan.FromMinutes(1), poll, CancellationToken.None);

        Assert.Equal(3, probes);
    }

    [Fact]
    public async Task Wait_DatabaseNotCreatedYet_KeepsWaiting()
    {
        int probes = 0;

        await ConnectorSchemaCheck.WaitForSchemaAsync(
            _ => ++probes < 3 ? throw new NotYetDbException() : Task.FromResult(true), TimeSpan.FromMinutes(1), poll, CancellationToken.None);

        Assert.Equal(3, probes);
    }

    [Fact]
    public async Task Wait_SchemaNeverAppears_FailsWhenTheWaitEnds()
    {
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ConnectorSchemaCheck.WaitForSchemaAsync(_ => Task.FromResult(false), TimeSpan.FromMilliseconds(50), poll, CancellationToken.None));

        Assert.Equal(ConnectorSchemaCheck.MissingMessage, error.Message);
    }

    [Fact]
    public async Task Wait_DatabaseNeverReachable_FailsWithTheDatabaseError()
    {
        await Assert.ThrowsAsync<NotYetDbException>(() =>
            ConnectorSchemaCheck.WaitForSchemaAsync(_ => throw new NotYetDbException(), TimeSpan.FromMilliseconds(50), poll, CancellationToken.None));
    }

    private sealed class NotYetDbException : DbException;
}
