using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sergin.Administration.Notifications.Application.Contracts;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>The module's tuning is validated at host start, and a bad value names its key.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationOptionsTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public void Options_Defaults()
    {
        NotificationOptions options = factory.Services.GetRequiredService<IOptions<NotificationOptions>>().Value;

        Assert.Equal(TimeSpan.FromDays(90), options.Retention);
        Assert.Equal(TimeSpan.FromHours(1), options.PurgeInterval);
        Assert.Equal(TimeSpan.FromMinutes(1), options.SummaryPollInterval);
    }

    [Theory]
    [InlineData("Retention", "00:00:10")]
    [InlineData("Retention", "-1.00:00:00")]
    [InlineData("Retention", "3651.00:00:00")]
    [InlineData("PurgeInterval", "00:00:00")]
    [InlineData("PurgeInterval", "2.00:00:00")]
    [InlineData("SummaryPollInterval", "00:00:00")]
    [InlineData("SummaryPollInterval", "02:00:00")]
    public void Options_BadValue_FailsStartNamingKey(string key, string value)
    {
        WebApplicationFactory<Program> misconfigured = factory.WithWebHostBuilder(builder =>
            builder.UseSetting($"Sergin:Notifications:{key}", value));

        // CreateClient is what builds and starts the host, so the failure surfaces here.
        OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => misconfigured.CreateClient());

        Assert.Contains($"Sergin:Notifications:{key}", failure.Message, StringComparison.Ordinal);
    }
}
