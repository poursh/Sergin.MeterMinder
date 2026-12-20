using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device model profile list prerenders (its detail and edit routes redirect: see <see cref="ConnectorRedirectTests"/>), and the drawer's
/// entry shows only to a holder of <c>permission.cn.device-model-profiles.read</c>.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfilePageTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task List_Renders()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/cn/device-model-profiles");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Device model profiles", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NavEntry_ShowsOnlyWithRead()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        TestCaller deviceReader = await tree.CreateGrantedCallerAsync(AuthorizationScope.RootId, DeviceProfilePermissions.Read.Permission);
        TestCaller modelReader = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId, DeviceProfilePermissions.Read.Permission, DeviceModelProfilePermissions.Read.Permission);

        string without = await GetHomeAsync(deviceReader);
        string with = await GetHomeAsync(modelReader);

        Assert.Contains("href=\"/cn/device-profiles\"", without, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/cn/device-model-profiles\"", without, StringComparison.Ordinal);
        Assert.Contains("href=\"/cn/device-model-profiles\"", with, StringComparison.Ordinal);
    }

    /// <summary>The home page, rendered for <paramref name="caller"/>: it has no breadcrumbs, so every link is the drawer's.</summary>
    private async Task<string> GetHomeAsync(IUserContext caller)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IUserContextFactory>(new FixedUserContextFactory(caller))));

        using HttpClient client = host.CreateClient();

        return await client.GetStringAsync(new Uri("/", UriKind.Relative));
    }

    private sealed class FixedUserContextFactory(IUserContext caller) : IUserContextFactory
    {
        public IUserContext CreateUserContext() => caller;
    }
}
