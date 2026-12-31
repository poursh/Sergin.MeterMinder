using System.Data.Common;
using System.Net;
using Dapper;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views.Parts;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device model profile list prerenders (its detail and edit routes redirect: see <see cref="DeviceCommunicationRedirectTests"/>), and the drawer's
/// entry shows only to a holder of <c>permission.dc.device-model-profiles.read</c>.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceModelProfilePageTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task List_Renders()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/dc/device-model-profiles");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Device model profiles", html, StringComparison.Ordinal);
    }

    // The rows load after the prerender, so the list's body is rendered here and asked to load. The
    // list is ordered by id and the database is shared: the lowest id keeps the row on the first page, whatever other tests add.
    [Fact]
    public async Task List_shows_each_standards_name()
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        IDeviceModelProfileRepository profiles = scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>();
        for (int other = 0; other < 12; other++)
        {
            profiles.Insert(DeviceModelProfile.Open(new DeviceModelReference(Guid.CreateVersion7())));
        }

        var model = new DeviceModelReference(Guid.CreateVersion7());
        profiles.Insert(DeviceModelProfile.Open(model, GoldcardDcuStandard.StandardCode));
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        using (DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync())
        {
            await connection.ExecuteAsync(
                "UPDATE dc.device_model_profile SET id = '00000000-0000-0000-0000-000000000001' WHERE device_model_id = @Model;", new { Model = model.Value });
        }

        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>()).Initialize("http://localhost/", "http://localhost/");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            GeneratedListBody<GetDeviceModelProfileListItem>? body = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<ListHost>(ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(ListHost.Captured)] = (Action<GeneratedListBody<GetDeviceModelProfileListItem>>)(instance => body = instance),
            }));
            await body!.ReloadAsync();

            return root.ToHtmlString();
        });

        Assert.Matches("<td[^>]*data-label=\"Device standard\"[^>]*>\\s*Goldcard DCU\\s*</td>", html);
        Assert.DoesNotContain("goldcard-dcu", html, StringComparison.Ordinal);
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

        Assert.Contains("href=\"/dc/device-profiles\"", without, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/dc/device-model-profiles\"", without, StringComparison.Ordinal);
        Assert.Contains("href=\"/dc/device-model-profiles\"", with, StringComparison.Ordinal);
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

    private sealed class ListHost : ComponentBase
    {
        [Parameter]
        public Action<GeneratedListBody<GetDeviceModelProfileListItem>> Captured { get; set; } = default!;

        [Inject]
        private AggregateViewRegistry Views { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<GeneratedListBody<GetDeviceModelProfileListItem>>(1);
            builder.AddComponentParameter(2, nameof(GeneratedListBody<GetDeviceModelProfileListItem>.Model), Views.For<DeviceModelProfile>());
            builder.AddComponentReferenceCapture(3, instance => Captured((GeneratedListBody<GetDeviceModelProfileListItem>)instance));
            builder.CloseComponent();
        }
    }
}
