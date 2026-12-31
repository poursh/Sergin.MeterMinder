using Microsoft.Extensions.Options;
using Sergin.MeterMinder.DeviceCommunication.Application.CosemRequests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

public class CosemOptionsTests
{
    // One late or lost sign of life must not expire a request that waits for a slot of its gateway.
    [Theory]
    [InlineData(0, false)]
    [InlineData(5, false)]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(30, true)]
    public void Unclaimed_window_is_clearly_above_the_sign_of_life(int seconds, bool valid)
    {
        ValidateOptionsResult result = new CosemOptionsValidator().Validate(null, new CosemOptions { UnclaimedSeconds = seconds });

        Assert.Equal(valid, result.Succeeded);
        Assert.True(valid || result.FailureMessage!.Contains("Sergin:Connector:Cosem:UnclaimedSeconds", StringComparison.Ordinal));
    }
}
