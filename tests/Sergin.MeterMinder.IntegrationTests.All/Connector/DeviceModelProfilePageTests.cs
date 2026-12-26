using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;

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

    // The rows load after the prerender, so the list's own field and component are rendered with a row.
    [Theory]
    [InlineData("generic", "Generic")]
    [InlineData("goldcard-dcu", "Goldcard DCU")]
    public async Task List_shows_the_standards_name(string code, string name)
    {
        FieldView field = Assert.Single(
            factory.Services.GetRequiredService<AggregateViewRegistry>().For<DeviceModelProfile>().ListFields,
            item => item.Name.Equals(nameof(GetDeviceModelProfileListItem.Standard), StringComparison.OrdinalIgnoreCase));
        var row = new GetDeviceModelProfileListItem(
            Guid.CreateVersion7(), Guid.CreateVersion7(), "model", "maker", new DeviceStandardCode(code), null, null, false, false, false);
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () => (await renderer.RenderComponentAsync(
            field.Component!,
            ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { ["Value"] = field.Get(row) }))).ToHtmlString());

        Assert.Equal(name, html.Trim());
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
