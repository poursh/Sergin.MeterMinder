using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.SharedKernel.Application.Securities.Users;

namespace Sergin.MeterMinder.Connector.IntegrationTests.Hosting;

public sealed class WorkerHostTests
{
    [Fact]
    public void AddSerginWorker_ResolvesASystemIdentity()
    {
        HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = "Host=localhost",
            ["Sergin:ApplicationName"] = "test",
        });

        builder.AddSerginWorker([], "connector");

        using IHost host = builder.Build();
        using IServiceScope scope = host.Services.CreateScope();
        IUserContext user = scope.ServiceProvider.GetRequiredService<IUserContext>();

        Assert.IsAssignableFrom<ISystemUserContext>(user);
        Assert.Equal("connector", user.UserName);
    }
}
