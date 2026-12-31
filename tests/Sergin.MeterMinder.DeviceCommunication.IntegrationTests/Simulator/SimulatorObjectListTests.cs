using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Domain.FirmwareObjectLists;
using Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Support;
using Sergin.MeterMinder.DeviceSimulator;

namespace Sergin.MeterMinder.DeviceCommunication.IntegrationTests.Simulator;

/// <summary>
/// <c>Simulator:ObjectListMismatchShare</c>: that share of the meters, counted from the last serial, leaves out one object and
/// lists another in a different version, so a development fleet shows the Differs state.
/// </summary>
public sealed class SimulatorObjectListTests
{
    [Fact]
    public async Task Mismatch_share_drops_one_object_and_moves_one_version()
    {
        IReadOnlyList<CosemObjectRow[]> lists = await SimulatedObjectLists.ReadAsync(4, new() { ["ObjectListMismatchShare"] = "0.5" });

        Assert.Equal(ObjectListState.Matches, ObjectListComparison.Of(lists[0], lists[1]).State);
        Assert.Equal(ObjectListState.Matches, ObjectListComparison.Of(lists[2], lists[3]).State);
        foreach (int index in new[] { 2, 3 })
        {
            var comparison = ObjectListComparison.Of(lists[0], lists[index]);

            Assert.Equal(ObjectListState.Differs, comparison.State);
            Assert.Equal(new CosemObjectRow(1, "0-0:96.1.5.255", 0), Assert.Single(comparison.Missing));
            Assert.Empty(comparison.Extra);
            Assert.Equal(new ObjectVersionDifference(1, "0-0:96.1.4.255", 0, 1), Assert.Single(comparison.OtherVersion));
        }
    }

    [Fact]
    public async Task Default_share_leaves_every_meter_alike()
    {
        IReadOnlyList<CosemObjectRow[]> lists = await SimulatedObjectLists.ReadAsync(2);

        Assert.Equal(ObjectListState.Matches, ObjectListComparison.Of(lists[0], lists[1]).State);
    }

    [Theory]
    [InlineData("ObjectListMismatchShare", "1.5")]
    [InlineData("ObjectListMismatchShare", "-0.1")]
    [InlineData("ObjectListMismatchShare", "NaN")]
    [InlineData("DemandingShare", "1.5")]
    [InlineData("DemandingShare", "-0.1")]
    [InlineData("DemandingShare", "NaN")]
    public async Task Share_outside_zero_to_one_fails_start(string key, string share)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Simulator:Security:AuthenticationKey"] = TestKeys.AuthenticationKeyHex,
            ["Simulator:Security:EncryptionKey"] = TestKeys.EncryptionKeyHex,
            ["Simulator:Security:MasterKey"] = TestKeys.MasterKeyHex,
            ["Simulator:" + key] = share,
        };
        HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddDeviceSimulator(builder.Configuration.GetSection("Simulator"));
        using IHost fleet = builder.Build();

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => fleet.StartAsync());

        Assert.Contains("Simulator:" + key, error.Message, StringComparison.Ordinal);
    }
}
