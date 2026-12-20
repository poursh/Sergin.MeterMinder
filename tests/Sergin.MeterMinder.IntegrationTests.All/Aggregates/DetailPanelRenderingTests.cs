using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.Administration.UserAccess.Domain.Scopes;
using Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Tasks;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates;

/// <summary>The generated detail views drawing the panels other modules add under a view's panel key, on the panel probe pages.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DetailPanelRenderingTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string FailedPanelText = "This part of the page could not be loaded.";

    private WebApplicationFactory<Program> host = default!;
    private ProbeUserContextFactory users = default!;
    private RbacScenario tree = default!;
    private PanelProbeStore store = default!;
    private PanelProbeSwitch panelSwitch = default!;
    private PlainProbeStore plainStore = default!;

    public async Task InitializeAsync()
    {
        host = TaskTestHost.Create(factory, builder => builder.ConfigureServices(services =>
        {
            ProbeHandlers.AddTo(services);
            ScheduleProbeUiModule.AddTo(services);
            ProbeUserContextFactory.AddTo(services);
            ViewProbeTestHost.AddTo(services);
            PlainProbeTestHost.AddTo(services);
            ParentProbeTestHost.AddTo(services);
            PanelProbeTestHost.AddTo(services);
        }));

        users = host.Services.GetRequiredService<ProbeUserContextFactory>();
        store = host.Services.GetRequiredService<PanelProbeStore>();
        panelSwitch = host.Services.GetRequiredService<PanelProbeSwitch>();
        plainStore = host.Services.GetRequiredService<PlainProbeStore>();
        await TaskTestHost.ResetSchemaAsync(host);
        tree = await RbacScenario.BuildAsync(host);
        users.Current = await tree.CreateGrantedCallerAsync(Scope.RootId.Value);
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Root_detail_renders_panel_with_record_id()
    {
        Guid root = store.AddRoot("Panel root alpha");

        string html = await GetAsync(PanelProbeRoutes.Detail(root));

        Assert.Contains($"panel:{root}", html, StringComparison.Ordinal);
        Assert.Contains("Panel root alpha", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FailedPanelText, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Child_detail_renders_panel_with_parent_id()
    {
        Guid root = store.AddRoot("Panel root beta");
        Guid child = store.AddChild(root, "Panel child beta");

        string html = await GetAsync(PanelProbeRoutes.ChildDetail(root, child));

        Assert.Contains($"child:{child}:{root}", html, StringComparison.Ordinal);
        Assert.Contains("Panel child beta", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task View_without_key_renders_no_panel()
    {
        Guid probe = plainStore.Add("Plain without key");

        string html = await GetAsync($"/tst/plain-probes/{probe}");

        Assert.Contains("Plain without key", html, StringComparison.Ordinal);
        Assert.DoesNotContain("panel:", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FailedPanelText, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failing_panel_shows_error_line_and_keeps_fields()
    {
        Guid root = store.AddRoot("Panel root gamma");
        Guid child = store.AddChild(root, "Panel child gamma");
        panelSwitch.Fail = true;

        string rootHtml = await GetAsync(PanelProbeRoutes.Detail(root));
        string childHtml = await GetAsync(PanelProbeRoutes.ChildDetail(root, child));

        Assert.Contains(FailedPanelText, rootHtml, StringComparison.Ordinal);
        Assert.Contains("Panel root gamma", rootHtml, StringComparison.Ordinal);
        Assert.Contains($"panel:{root}", rootHtml, StringComparison.Ordinal);
        Assert.Contains(FailedPanelText, childHtml, StringComparison.Ordinal);
        Assert.Contains("Panel child gamma", childHtml, StringComparison.Ordinal);
        Assert.Contains($"child:{child}:{root}", childHtml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Child_reload_bumps_generation()
    {
        Guid root = store.AddRoot("Panel root delta");
        Guid child = store.AddChild(root, "Panel child delta");
        SerginGeneratedChildDetailView<PanelRoot, PanelChild>? view = null;

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost{PanelProbeRoutes.ChildDetail(root, child)}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ChildViewHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(ChildViewHost.RootId)] = root,
                    [nameof(ChildViewHost.Id)] = child,
                    [nameof(ChildViewHost.Capture)] = (Action<SerginGeneratedChildDetailView<PanelRoot, PanelChild>>)(instance => view = instance),
                }));

            int generation = view!.Generation;
            int loads = store.Loads;

            await view.ReloadAsync();

            Assert.Equal(generation + 1, view.Generation);
            Assert.True(store.Loads > loads);
        });
    }

    [Fact]
    public async Task Failed_panel_recovers_when_the_view_reloads()
    {
        Guid root = store.AddRoot("Panel root epsilon");
        Guid child = store.AddChild(root, "Panel child epsilon");
        panelSwitch.Fail = true;
        SerginGeneratedChildDetailView<PanelRoot, PanelChild>? view = null;

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost{PanelProbeRoutes.ChildDetail(root, child)}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            Func<string> page = (await renderer.RenderComponentAsync<ChildViewHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    [nameof(ChildViewHost.RootId)] = root,
                    [nameof(ChildViewHost.Id)] = child,
                    [nameof(ChildViewHost.Capture)] = (Action<SerginGeneratedChildDetailView<PanelRoot, PanelChild>>)(instance => view = instance),
                }))).ToHtmlString;

            Assert.Contains(FailedPanelText, WebUtility.HtmlDecode(page()), StringComparison.Ordinal);

            panelSwitch.Fail = false;
            await view!.ReloadAsync();

            string html = WebUtility.HtmlDecode(page());
            Assert.DoesNotContain(FailedPanelText, html, StringComparison.Ordinal);
            Assert.Contains($"child:{child}:{root}", html, StringComparison.Ordinal);
        });
    }

    private async Task<string> GetAsync(string path)
    {
        using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using HttpResponseMessage response = await client.GetAsync(new Uri(path, UriKind.Relative));

        string body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {response.StatusCode}: {body[..Math.Min(body.Length, 3000)]}");

        return body;
    }

    /// <summary>The panel probe's child detail view under the providers it renders into, handing the test the view.</summary>
    private sealed class ChildViewHost : ComponentBase
    {
        [Parameter]
        public Guid RootId { get; set; }

        [Parameter]
        public Guid Id { get; set; }

        [Parameter]
        public Action<SerginGeneratedChildDetailView<PanelRoot, PanelChild>> Capture { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<SerginGeneratedChildDetailView<PanelRoot, PanelChild>>(1);
            builder.AddComponentParameter(2, nameof(RootId), RootId);
            builder.AddComponentParameter(3, nameof(Id), Id);
            builder.AddComponentReferenceCapture(4, instance => Capture((SerginGeneratedChildDetailView<PanelRoot, PanelChild>)instance));
            builder.CloseComponent();
        }
    }
}
