using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.CosemRequests;
using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.SharedKernel.Infrastructure.Times;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public class CosemRequestWorkerTests
{
    // Otherwise the worker seems to run, claims nothing, and its sign of life keeps the waiting requests pending for ever.
    [Fact]
    public async Task Unexpected_failure_of_the_claim_loop_ends_the_worker()
    {
        using var online = new OnlineDevices(NullLogger<OnlineDevices>.Instance);
        var directory = new InMemoryDeviceDirectory();
        var sessions = new MeterSessions();
        var reader = new MeterReader(
            directory, online, new InMemoryObjectListStore(), sessions, new GatewayInvokeIds(), new DefaultDateTimeProvider(), NullLogger<MeterReader>.Instance);
        var reads = new GatewayMeterReads(
            directory, new IdentifiedDevices(), reader, Options.Create(new ConnectorListenerOptions()), TimeProvider.System, NullLogger<GatewayMeterReads>.Instance);
        using var worker = new CosemRequestWorker(
            new BrokenQueue(), online, sessions, directory, new NoSender(), TestCosemSecrets.Create(), reads, NullLogger<CosemRequestWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class BrokenQueue : ICosemRequestQueue
    {
        public Task WaitForWorkAsync(TimeSpan max, CancellationToken cancellationToken) => throw new InvalidOperationException("broken");

        public Task<IReadOnlyList<CosemWork>> ClaimAsync(
            IReadOnlyCollection<string> directNames, IReadOnlyCollection<GatewayCapacity> gateways, string claimedBy, int max, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CosemWork>>([]);

        public Task TouchAsync(IReadOnlyCollection<string> gatewayNames, IReadOnlyCollection<Guid> inFlight, string claimedBy, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<bool> StartAsync(Guid id, string claimedBy, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<bool> CompleteAsync(
            Guid id, string claimedBy, bool succeeded, string? resultCode, string? resultXml, string? error, DateTime connectedAtUtc, CancellationToken cancellationToken)
            => Task.FromResult(false);

        public Task<bool> ReleaseAsync(Guid id, string claimedBy, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NoSender : ICosemRequestSender
    {
        public Task<CosemSendResult> SendAsync(DeviceConnection connection, CosemWork work, DeviceEndpoint? behindGateway, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
