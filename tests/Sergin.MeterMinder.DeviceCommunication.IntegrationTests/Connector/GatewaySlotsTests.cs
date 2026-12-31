using Sergin.MeterMinder.DeviceCommunication.Infrastructure.Dlms;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Connector;

public class GatewaySlotsTests
{
    [Fact]
    public async Task Slots_never_exceed_capacity()
    {
        var slots = new GatewaySlots(3);

        IDisposable?[] taken = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(slots.TryTake)));

        Assert.Equal(3, taken.Count(slot => slot is not null));
        Assert.Equal(0, slots.Free);
        Assert.Null(slots.TryTake());

        Array.ForEach(taken, slot => slot?.Dispose());

        Assert.Equal(3, slots.Free);
    }

    [Fact]
    public async Task Returning_a_slot_twice_frees_one()
    {
        var slots = new GatewaySlots(2);
        IDisposable first = slots.TryTake()!;
        using IDisposable second = slots.TryTake()!;

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(first.Dispose)));

        Assert.Equal(1, slots.Free);
        Assert.NotNull(slots.TryTake());
        Assert.Null(slots.TryTake());
    }
}
