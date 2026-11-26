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
        Assert.Equal([typeof(NotificationBell)], catalog.AppBarComponents);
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

    private sealed class SlotModule(IReadOnlyCollection<Type> appBar, IReadOnlyCollection<Type> banners) : ISerginWebUiModule
    {
        private static Assembly NoComponents => typeof(SerginNavItem).Assembly;

        public string Name => nameof(SlotModule);

        public string Schema => "slot";

        public Assembly ApplicationAssembly => NoComponents;

        public Assembly ContractsAssembly => NoComponents;

        public Assembly ConfigurationsAssembly => NoComponents;

        public Assembly UiAssembly => NoComponents;

        public SerginNavGroup NavGroup => new(TestText.Of("Slot"), string.Empty, Order: 999);

        public IReadOnlyCollection<SerginNavItem> NavItems => [];

        public IReadOnlyCollection<Type> AppBarComponents => appBar;

        public IReadOnlyCollection<Type> PageBannerComponents => banners;

        public void AddServices(IServiceCollection services, IConfigurationSection configuration)
        {
        }

        public Task MigrateAsync(IServiceProvider services) => Task.CompletedTask;
    }
}
