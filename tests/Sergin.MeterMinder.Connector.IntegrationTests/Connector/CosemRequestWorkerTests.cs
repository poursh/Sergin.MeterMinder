using Microsoft.Extensions.Logging.Abstractions;
using Sergin.Dlms.Connections;
using Sergin.MeterMinder.Connector.Infrastructure.CosemRequests;
using Sergin.MeterMinder.Connector.Infrastructure.Dlms;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public class CosemRequestWorkerTests
{
    // Otherwise the worker seems to run, claims nothing, and its sign of life keeps the waiting requests pending for ever.
    [Fact]
    public async Task Unexpected_failure_of_the_claim_loop_ends_the_worker()
    {
        using var online = new OnlineDevices(NullLogger<OnlineDevices>.Instance);
        using var worker = new CosemRequestWorker(
            new BrokenQueue(), online, new MeterSessions(), new InMemoryDeviceDirectory(), new NoSender(), NullLogger<CosemRequestWorker>.Instance);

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
