using Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Sync;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>Sync reports its progress stage by stage; a later stage never reports less than an earlier one did.</summary>
public sealed class SyncProgressTests
{
    [Theory]
    [InlineData(0L)]
    [InlineData(10L)]
    [InlineData(500L)]
    [InlineData(1200L)]
    [InlineData(100_000L)]
    public void Progress_never_goes_backwards_across_stages(long total)
    {
        int pages = total <= 0 ? 1 : (int)((total + 499) / 500);
        List<int> reported = [];

        foreach (SyncFromDeviceManagementCommandHandler.SyncStage stage in Enum.GetValues<SyncFromDeviceManagementCommandHandler.SyncStage>())
        {
            for (int page = 1; page <= pages; page++)
            {
                reported.Add(SyncFromDeviceManagementCommandHandler.Percent(stage, page, total));
            }
        }

        Assert.Equal(reported.Order(), reported);
        Assert.All(reported, percent => Assert.InRange(percent, 0, 90));
    }
}
