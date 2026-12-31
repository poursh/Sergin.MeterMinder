using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using DcDevice = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.Device;
using DcDeviceKind = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceKind;
using DcDeviceModel = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.DeviceModel;
using ManufacturerReference = Sergin.MeterMinder.DeviceCommunication.Domain.Devices.ManufacturerReference;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The copy's rules, without a database: a newer source time applies, an older or equal one is dropped (compared at
/// Postgres' microsecond precision), a removed model takes no later change, and a removal applies whatever its time.
/// </summary>
public sealed class DeviceCopyRuleTests
{
    // A whole microsecond, so the sub-microsecond cases below are exact.
    private static readonly DateTime t = new(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

    private static readonly DeviceModelReference model = new(Guid.CreateVersion7());

    private static readonly ManufacturerReference manufacturer = new(Guid.CreateVersion7());

    [Fact]
    public void Apply_Newer_Applies()
    {
        var device = DcDevice.Record(new DeviceReference(Guid.CreateVersion7()), "old", model, t);

        Assert.True(device.Apply("new", model, t.AddSeconds(1)));
        Assert.Equal("new", device.DeviceIdText);
        Assert.Equal(t.AddSeconds(1), device.SourceOccurredAtUtc);
    }

    [Fact]
    public void Apply_Older_IsDropped()
    {
        var device = DcDevice.Record(new DeviceReference(Guid.CreateVersion7()), "new", model, t);

        Assert.False(device.Apply("old", model, t.AddSeconds(-1)));
        Assert.Equal("new", device.DeviceIdText);
    }

    [Fact]
    public void Apply_EqualTime_IsDropped()
    {
        var device = DcDevice.Record(new DeviceReference(Guid.CreateVersion7()), "first", model, t);

        Assert.False(device.Apply("second", model, t));
        Assert.Equal("first", device.DeviceIdText);
    }

    [Fact]
    public void Apply_OlderWithinTheSameMicrosecond_IsDropped()
    {
        var device = DcDevice.Record(new DeviceReference(Guid.CreateVersion7()), "newer", model, t.AddTicks(9));

        Assert.False(device.Apply("older", model, t.AddTicks(5)));
        Assert.Equal("newer", device.DeviceIdText);
    }

    [Fact]
    public void RemovedModel_IgnoresALaterApply()
    {
        var copy = DcDeviceModel.Record(model, "name", manufacturer, t, DcDeviceKind.Meter);
        Assert.True(copy.MarkRemoved(t.AddSeconds(1)));

        Assert.False(copy.Apply("renamed", manufacturer, t.AddSeconds(2)));
        Assert.Equal("name", copy.Name);
    }

    [Fact]
    public void MarkRemoved_AppliesEvenWhenOlder()
    {
        var copy = DcDeviceModel.Record(model, "name", manufacturer, t.AddSeconds(2), DcDeviceKind.Meter);

        Assert.True(copy.MarkRemoved(t.AddSeconds(1)));
        Assert.Equal(t.AddSeconds(1), copy.RemovedAtUtc);
    }
}
