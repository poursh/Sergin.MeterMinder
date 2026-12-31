using System.Net;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation;
using Sergin.SharedKernel.Presentation.Blazor.Modules;
using Sergin.SharedKernel.Presentation.Blazor.Navigation;

namespace Sergin.MeterMinder.IntegrationTests.All.Shell;

[Collection(nameof(IntegrationTestCollection))]
public sealed partial class ModulePageRenderingTests(SerginWebApiFactory<Program> factory)
{
    /// <summary>
    /// The one anchor in the shell whose href is the site root — the home nav entry. Matching on
    /// <c>&lt;a</c> rather than the href alone keeps it off <c>App.razor</c>'s <c>&lt;base href="/" /&gt;</c>.
    /// </summary>
    [GeneratedRegex("<a[^>]*href=\"/\"[^>]*>")]
    private static partial Regex HomeNavAnchor();

    /// <summary>
    /// The toggle button of each drawer group: MudNavGroup renders one per group, labelled
    /// <c>Toggle {title}</c>, whose <c>aria-expanded</c> says whether the group is open.
    /// </summary>
    [GeneratedRegex("<button[^>]*aria-expanded=\"(?<expanded>true|false)\"[^>]*aria-label=\"Toggle (?<title>[^\"]+)\"")]
    private static partial Regex NavGroupToggle();

    [GeneratedRegex("<[^>]*class=\"[^\"]*sergin-nav-caption[^\"]*\"[^>]*>(?<caption>[^<]*)<")]
    private static partial Regex NavCaption();

    [Theory]
    [InlineData("/")]
    [InlineData("/dm/devices")]
    [InlineData("/ua/users")]
    [InlineData("/nt/messages")]
    [InlineData("/nt/messages/new")]
    [InlineData("/dm/manufacturers")]
    [InlineData("/dm/devices/new")]
    [InlineData("/ua/users/new")]
    [InlineData("/dm/manufacturers/new")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/models/new")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/models/01920000-0000-7000-8000-000000000002")]
    [InlineData("/dm/devices/01920000-0000-7000-8000-000000000001/edit")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/edit")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/models/01920000-0000-7000-8000-000000000002/edit")]
    public async Task Page_RendersServerSide_WithNavFromBothModules(string path)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await response.Content.ReadAsStringAsync();

        // Both modules contributed nav entries, so the shell composed them.
        Assert.Contains("/dm/devices", html, StringComparison.Ordinal);
        Assert.Contains("/dm/manufacturers", html, StringComparison.Ordinal);
        Assert.Contains("/ua/users", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each module's entries sit in its drawer group (the Administration modules share one), and only the group of
    /// the page shown is open — on a detail page too, under the same prefix rule that lights its section's entry.
    /// </summary>
    [Theory]
    [InlineData("/dm/devices", "Device Management")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/edit", "Device Management")]
    [InlineData("/ua/users", "Administration")]
    [InlineData("/ua/users/new", "Administration")]
    [InlineData("/ua/scopes", "Administration")]
    [InlineData("/st/languages", "Administration")]
    [InlineData("/nt/messages", "Administration")]
    [InlineData("/dc/connection-profiles", "Device Communication")]
    [InlineData("/dc/device-model-profiles", "Device Communication")]
    public async Task Drawer_GroupsEntriesByModule_AndOpensTheCurrentPagesGroup(string path, string openGroup)
    {
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(path);

        IReadOnlyDictionary<string, bool> groups = NavGroupToggle().Matches(html).ToDictionary(
            match => match.Groups["title"].Value,
            match => match.Groups["expanded"].Value == "true",
            StringComparer.Ordinal);

        Assert.Equal(["Administration", "Device Communication", "Device Management"], groups.Keys.Order(StringComparer.Ordinal));
        Assert.All(groups, group => Assert.Equal(group.Key == openGroup, group.Value));
    }

    /// <summary>
    /// UserAccess and Settings both return the shared Administration group, so the drawer holds one section for
    /// them, ordered by entry: Users (200), Scopes (210), Languages (300).
    /// </summary>
    [Fact]
    public void Drawer_AdministrationGroup_HoldsUsersScopesLanguagesAndTaskRuns()
    {
        SerginNavSection administration = factory.Services.GetRequiredService<SerginUiModuleCatalog>().NavSections
            .Single(section => section.Group == SerginNavGroups.Administration);

        Assert.Equal(["/ua/users", "/ua/scopes", "/st/languages", "/sys/tasks/runs", "/nt/messages"], administration.Items.Select(item => item.Href));
    }

    /// <summary>
    /// The shared Administration group captions each module's entries; Device Management, a group of one module,
    /// carries no caption. The dev user sees every entry, so both captions render.
    /// </summary>
    [Fact]
    public async Task Drawer_AdministrationGroup_CaptionsEachModule()
    {
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync("/");

        Assert.Equal(["User Access", "Settings", "Tasks", "Notifications"], NavCaption().Matches(html).Select(match => match.Groups["caption"].Value.Trim()));
    }

    /// <summary>
    /// Home belongs to no module: it stays a top-level entry and every group starts closed.
    /// </summary>
    [Fact]
    public async Task Drawer_OnTheHomePage_OpensNoGroup()
    {
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync("/");

        MatchCollection groups = NavGroupToggle().Matches(html);

        Assert.Equal(3, groups.Count);
        Assert.All(groups, group => Assert.Equal("false", group.Groups["expanded"].Value));
    }

    [Theory]
    [InlineData("/dm/devices")]
    [InlineData("/dm/manufacturers")]
    [InlineData("/ua/users")]
    [InlineData("/dm/devices/01920000-0000-7000-8000-000000000001/edit")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/edit")]
    [InlineData("/dm/manufacturers/01920000-0000-7000-8000-000000000001/models/01920000-0000-7000-8000-000000000002/edit")]
    public async Task ModulePage_IsInteractive_NotStaticallyRenderedOnly(string path)
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await response.Content.ReadAsStringAsync();

        // The prerenderer emits a <!--Blazor:{"type":"server",...}--> marker per interactive component.
        // Without an @rendermode on <Routes>, the whole app silently falls back to static SSR: every page
        // still returns 200 with markup, but OnAfterRenderAsync never runs, so MudTable's ServerData
        // callback is never invoked and every grid renders permanently empty. Asserting 200 alone
        // cannot see that, which is exactly how it reached review once already.
        Assert.Contains("\"type\":\"server\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HomePage_RendersConfiguredHomeComponent_AndHomeNavEntry()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/");

        // 200 is the whole point of this test. Before the home slot existed, every @page in the solution
        // was module-owned and schema-prefixed, so "/" matched no mapped Razor component endpoint and
        // routing returned an empty 404 — Routes.razor's <NotFound> fragment never ran, because the
        // request was rejected before Blazor saw it.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await response.Content.ReadAsStringAsync();

        // Program.cs fills the slot with MeterMinderHome. Asserting on its own copy rather than the
        // shared prompt keeps this a test of the seam: SharedKernel's SerginWelcome fallback would
        // satisfy a more generic assertion without the host's registration ever being honoured.
        Assert.Contains(
            "A head-end system for smart electricity, gas, and water meters.", html, StringComparison.Ordinal);

        // The shell composed its own home entry alongside the modules'.
        Assert.Matches(HomeNavAnchor(), html);
    }

    [Fact]
    public async Task HomeNavLink_IsNotActive_OnAModulePage()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/dm/devices");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await response.Content.ReadAsStringAsync();

        Match homeLink = HomeNavAnchor().Match(html);

        Assert.True(homeLink.Success, "The home nav entry should render on every page.");

        // NavLink's prefix matching treats any href ending in a non-alphanumeric character as a prefix of
        // everything below it, so a root href under the menu's default Match would light up on every page
        // in the app. SerginNavMenu switches the root to NavLinkMatch.All; this is what proves it.
        Assert.DoesNotContain("active", homeLink.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shell_RendersConfiguredApplicationName_InAppBar()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/dm/devices");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await response.Content.ReadAsStringAsync();

        // Read the expected value out of the host's own configuration rather than hard-coding it, so
        // renaming the application in appsettings.json doesn't break this test. The app bar hard-coded
        // "Sergin" before this was configurable, so finding the *configured* value proves the whole chain:
        // the option bound off the Sergin section, survived validation, and reached SerginMainLayout.
        string configuredName = factory.Services
            .GetRequiredService<IOptions<SerginApplicationOptions>>().Value.ApplicationName;

        Assert.Contains(configuredName, html, StringComparison.Ordinal);

        // SerginMainLayout also supplies a default <PageTitle>, but it must stay a *fallback* — a page that
        // declares its own title still wins, because HeadOutlet keeps the last one rendered.
        Assert.Contains("<title>Devices</title>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UserListPage_AndCreateUserPage_BothRender()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage listResponse = await client.GetAsync("/ua/users");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);

        HttpResponseMessage createResponse = await client.GetAsync("/ua/users/new");

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        Assert.Contains("User name", await createResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManufacturerListPage_AndManufacturerCreatePage_BothRender()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage listResponse = await client.GetAsync("/dm/manufacturers");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Contains(
            "<title>Manufacturers</title>", await listResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        HttpResponseMessage createResponse = await client.GetAsync("/dm/manufacturers/new");

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);

        // The address field is what distinguishes this form from every other create page in the shell.
        Assert.Contains("Address", await createResponse.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
