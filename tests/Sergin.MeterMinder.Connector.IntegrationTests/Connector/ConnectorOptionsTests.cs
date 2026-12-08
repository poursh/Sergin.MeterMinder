using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sergin.MeterMinder.Connector.IntegrationTests.Support;
using Sergin.MeterMinder.Hosts.Connector;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Connector;

public class ConnectorOptionsTests
{
    private static IHost Build(string systemTitle)
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:Connector:Port"] = "0",
            ["Sergin:Connector:ClientSystemTitle"] = systemTitle,
            ["Sergin:Connector:AuthenticationKey"] = TestKeys.AuthenticationKeyHex,
            ["Sergin:Connector:EncryptionKey"] = TestKeys.EncryptionKeyHex,
        });
        builder.AddSerginConnector();
        return builder.Build();
    }

    [Fact]
    public async Task Options_BadSystemTitle_FailsStartNamingTheKey()
    {
        using IHost host = Build("TOO-LONG-TITLE");

        OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync());

        Assert.Contains("Sergin:Connector:ClientSystemTitle", error.Message, StringComparison.Ordinal);
    }
}
