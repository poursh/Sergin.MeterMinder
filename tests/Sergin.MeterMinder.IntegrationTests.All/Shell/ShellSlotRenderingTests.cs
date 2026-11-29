using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Modules;
using Sergin.SharedKernel.Presentation.Blazor.Modules;

namespace Sergin.MeterMinder.IntegrationTests.All.Shell;

/// <summary>
/// The shell's two module slots: components a module adds to the app bar and above the page body. The real host's
/// catalog is replaced by one that also holds a probe module, so the slots are proved apart from any real module.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ShellSlotRenderingTests(SerginWebApiFactory<Program> factory)
{
    private const string AppBarMarker = "probe-appbar-marker";
    private const string BannerMarker = "probe-banner-marker";

    [Fact]
    public async Task AppBarSlot_RendersModuleComponent()
    {
        string html = await GetAsync(new SlotModule([typeof(AppBarProbe)], []));

        Assert.Contains(AppBarMarker, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BannerSlot_RendersAboveBreadcrumbs()
    {
        string html = await GetAsync(new SlotModule([], [typeof(BannerProbe)]));

        int banner = html.IndexOf(BannerMarker, StringComparison.Ordinal);
        int breadcrumbs = html.IndexOf("<nav aria-label=\"Breadcrumb\">", StringComparison.Ordinal);

        Assert.True(banner >= 0, "banner marker missing");
        Assert.True(breadcrumbs > banner, $"banner at {banner}, breadcrumbs at {breadcrumbs}");
    }

    [Fact]
    public async Task RealHost_SlotsHoldOnlyTheNotificationComponents()
    {
        using HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(new Uri("/dm/devices", UriKind.Relative));
        SerginUiModuleCatalog catalog = factory.Services.GetRequiredService<SerginUiModuleCatalog>();

        Assert.DoesNotContain(AppBarMarker, html, StringComparison.Ordinal);
        Assert.DoesNotContain(BannerMarker, html, StringComparison.Ordinal);
        Assert.Empty(catalog.AppBarComponents);
        SerginAppBarPanelSection inbox = Assert.Single(catalog.AppBarPanelSections);
        Assert.Equal(typeof(NotificationPanelWatcher), inbox.Watcher);
        Assert.True(inbox.RecordsFinishedRuns);
        Assert.Equal([typeof(NotificationBanner)], catalog.PageBannerComponents);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Catalog_RefusesNonComponentType(bool inAppBar)
    {
        Type[] bad = [typeof(string)];
        SlotModule module = inAppBar ? new SlotModule(bad, []) : new SlotModule([], bad);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => new SerginUiModuleCatalog([module]));

        Assert.Contains(nameof(SlotModule), error.Message, StringComparison.Ordinal);
        Assert.Contains(typeof(string).FullName!, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_SortsSectionsByOrder_ThenModuleOrder()
    {
        SlotModule a = new([], [], [Section(200, "A"), Section(100, "A")], "A");
        SlotModule b = new([], [], [Section(100, "B")], "B");

        SerginUiModuleCatalog catalog = new([a, b]);

        Assert.Equal([(100, "A"), (100, "B"), (200, "A")], catalog.AppBarPanelSections.Select(s => (s.Order, s.Icon)));
    }

    [Fact]
    public void Catalog_RecordsFinishedRuns_IsTrueWhenAnySectionSetsIt()
    {
        Assert.False(new SerginUiModuleCatalog([new SlotModule([], [], [Section(100, "A")])]).RecordsFinishedRuns);
        Assert.True(new SerginUiModuleCatalog([new SlotModule([], [], [Section(100, "A"), Section(110, "A") with { RecordsFinishedRuns = true }])]).RecordsFinishedRuns);
    }

    [Theory]
    [InlineData("Watcher")]
    [InlineData("Body")]
    [InlineData("Actions")]
    public void Catalog_RefusesABadPanelSectionType(string member)
    {
        SerginAppBarPanelSection good = Section(100, "A");
        SerginAppBarPanelSection bad = member switch
        {
            "Watcher" => good with { Watcher = typeof(string) },
            "Body" => good with { Body = typeof(string) },
            _ => good with { Actions = typeof(string) },
        };
        SlotModule module = new([], [], [bad]);

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => new SerginUiModuleCatalog([module]));

        Assert.Contains($"Module {module.Name} lists System.String in AppBarPanelSections.{member}", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithAppBarPanelSections_ReplacesOnlyTheSections()
    {
        SerginUiModuleCatalog catalog = new([new SlotModule([typeof(AppBarProbe)], [], [Section(100, "A")])]);
        SerginAppBarPanelSection[] replacement = [Section(5, "Z")];

        SerginUiModuleCatalog replaced = catalog.WithAppBarPanelSections(replacement);

        Assert.Equal(catalog.NavSections, replaced.NavSections);
        Assert.Equal(catalog.AppBarComponents, replaced.AppBarComponents);
        Assert.Equal(replacement, replaced.AppBarPanelSections);
    }

    private static SerginAppBarPanelSection Section(int order, string icon)
        => new(TestText.Of("Probe"), icon, order, typeof(ProbeWatcher), typeof(ProbeBody), typeof(ProbeActions));

    private async Task<string> GetAsync(SlotModule probe)
    {
        await using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                SerginUiModuleCatalog real = factory.Services.GetRequiredService<SerginUiModuleCatalog>();
                services.AddSingleton(new SerginUiModuleCatalog([.. real.Modules, probe], real.ShellEntries));
            }));
        using HttpClient client = host.CreateClient();

        return await client.GetStringAsync(new Uri("/dm/devices", UriKind.Relative));
    }

    private sealed class AppBarProbe : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddMarkupContent(0, $"<span>{AppBarMarker}</span>");
    }

    private sealed class BannerProbe : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddMarkupContent(0, $"<div>{BannerMarker}</div>");
    }

    private sealed class ProbeWatcher : ComponentBase;

    private sealed class ProbeBody : ComponentBase;

    private sealed class ProbeActions : ComponentBase;

    private sealed class SlotModule(
        IReadOnlyCollection<Type> appBar,
        IReadOnlyCollection<Type> banners,
        IReadOnlyCollection<SerginAppBarPanelSection>? sections = null,
        string? name = null) : ISerginWebUiModule
    {
        private static Assembly NoComponents => typeof(SerginNavItem).Assembly;

        public string Name => name ?? nameof(SlotModule);

        public string Schema => "slot";

        public Assembly ApplicationAssembly => NoComponents;

        public Assembly ContractsAssembly => NoComponents;

        public Assembly ConfigurationsAssembly => NoComponents;

        public Assembly UiAssembly => NoComponents;

        public SerginNavGroup NavGroup => new(TestText.Of("Slot"), string.Empty, Order: 999);

        public IReadOnlyCollection<SerginNavItem> NavItems => [];

        public IReadOnlyCollection<Type> AppBarComponents => appBar;

        public IReadOnlyCollection<Type> PageBannerComponents => banners;

        public IReadOnlyCollection<SerginAppBarPanelSection> AppBarPanelSections => sections ?? [];

        public void AddServices(IServiceCollection services, IConfigurationSection configuration)
        {
        }

        public Task MigrateAsync(IServiceProvider services) => Task.CompletedTask;
    }
}
