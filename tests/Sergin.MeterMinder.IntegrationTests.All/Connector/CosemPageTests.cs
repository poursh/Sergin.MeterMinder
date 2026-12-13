using System.Data.Common;
using System.Net;
using Dapper;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The COSEM commands page, <c>/cn/devices/{dmDeviceId}/cosem</c>, prerendered: the guided list of a FID2 device's catalog,
/// the Free-form tab only for its permission, the messages for a Generic device without free-form and for a device without
/// a profile, not found for a device out of reach, the history newest first, and the link from DeviceManagement's device.
/// A page rendered for another caller goes through <see cref="HtmlRenderer"/> in a scope holding that caller.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemPageTests(SerginWebApiFactory<Program> factory)
{
    private const string FreeForm = "Free-form";

    private readonly CosemCommandValidationTests profiles = new(factory);

    [Fact]
    public async Task Page_renders_guided_for_fid2()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync(Route(device));
        string html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("COSEM commands", html, StringComparison.Ordinal);
        Assert.Contains(">FID2<", html, StringComparison.Ordinal);
        Assert.Contains("Guided", html, StringComparison.Ordinal);
        Assert.Contains("Clock — read time", html, StringComparison.Ordinal);
        Assert.Contains("Disconnect control — disconnect", html, StringComparison.Ordinal);
        Assert.Contains(FreeForm, html, StringComparison.Ordinal);

        // The trail leads back to the DeviceManagement device.
        Assert.Contains($"href=\"/dm/devices/{device}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Free_form_tab_hidden_without_permission()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ReadyProfileAsync(tree.Feeder1);
        TestCaller operatorCaller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);
        TestCaller engineer = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemFreeForm.Permission);

        string operatorPage = await RenderAsync(device, operatorCaller, tree.North);
        string engineerPage = await RenderAsync(device, engineer, tree.North);

        Assert.Contains("Clock — set to HES time", operatorPage, StringComparison.Ordinal);
        Assert.DoesNotContain(FreeForm, operatorPage, StringComparison.Ordinal);
        Assert.Contains(FreeForm, engineerPage, StringComparison.Ordinal);

        // Without the write right, the guided list offers the reads only.
        Assert.Contains("Clock — read time", engineerPage, StringComparison.Ordinal);
        Assert.DoesNotContain("Clock — set to HES time", engineerPage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Generic_device_without_free_form_shows_no_guided_message()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid device) = await profiles.ProfileOnDeviceAsync(tree.Feeder1);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission, DeviceProfilePermissions.CosemWrite.Permission);

        string html = await RenderAsync(device, caller, tree.North);

        Assert.Contains("No guided commands for this device standard", html, StringComparison.Ordinal);
        Assert.DoesNotContain(FreeForm, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Device_without_profile_shows_no_profile_message()
    {
        (Guid profile, Guid device) = await profiles.ProfileOnDeviceAsync(AuthorizationScope.RootId);
        await ExecuteAsync("DELETE FROM cn.device_profile WHERE id = @Id;", profile);
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        Assert.Contains("This device has no Connector profile", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Guided", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Out_of_scope_device_is_not_found()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (_, Guid inReach) = await profiles.ReadyProfileAsync(tree.Feeder1);
        (_, Guid outOfReach) = await profiles.ReadyProfileAsync(tree.South);
        TestCaller caller = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.CosemRead.Permission);

        string refused = await RenderAsync(outOfReach, caller, tree.North);
        string reached = await RenderAsync(inReach, caller, tree.North);

        Assert.Contains("Not found", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("Clock — read time", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("Not found", reached, StringComparison.Ordinal);
        Assert.Contains("Clock — read time", reached, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_lists_newest_first()
    {
        (Guid profile, Guid device) = await profiles.ReadyProfileAsync();
        DateTime now = DateTime.UtcNow;
        await InsertFinishedAsync(profile, device, "clock.time.get", 8, "0-0:1.0.0.255", 2, now.AddMinutes(-2));
        await InsertFinishedAsync(profile, device, "disconnect.output-state.get", 70, "0-0:96.3.10.255", 2, now.AddMinutes(-1));
        HttpClient client = factory.CreateClient();

        string html = WebUtility.HtmlDecode(await client.GetStringAsync(Route(device)));

        int history = html.IndexOf("cosem-history", StringComparison.Ordinal);
        Assert.True(history >= 0, "The page has no history.");
        string rows = html[history..];
        int newer = rows.IndexOf("Disconnect control — read output state", StringComparison.Ordinal);
        int older = rows.IndexOf("Clock — read time", StringComparison.Ordinal);
        Assert.True(newer >= 0 && older > newer, $"Expected the newer request first (newer at {newer}, older at {older}).");

        // The current-request card opens on the newest request, with its result read.
        Assert.Contains("Disconnected", html, StringComparison.Ordinal);

        // The meter answered a minute ago: the header says it is online.
        Assert.Contains("Connection", html, StringComparison.Ordinal);
        Assert.Contains("Online", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dm_device_detail_has_cosem_link()
    {
        (_, Guid device) = await profiles.ReadyProfileAsync();
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/dm/devices/{device}");

        Assert.Contains("COSEM commands", html, StringComparison.Ordinal);
        Assert.Contains(Route(device), html, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_catalog_entry_has_a_label()
    {
        foreach (CosemCatalogEntry entry in Fid2CosemCatalog.Instance.Entries)
        {
            Assert.NotNull(CosemUiTexts.EntryLabel(entry.Key));
        }
    }

    private static string Route(Guid device) => $"/cn/devices/{device}/cosem";

    /// <summary>Renders the page as <paramref name="caller"/> in <paramref name="scopeId"/>, as a circuit holding them would.</summary>
    private async Task<string> RenderAsync(Guid device, IUserContext caller, Guid scopeId)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost{Route(device)}");

        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<CosemPage>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(CosemPage.DeviceId)] = device }));
            await root.QuiescenceTask;

            return WebUtility.HtmlDecode(root.ToHtmlString());
        });
    }

    /// <summary>A request the meter already answered, written straight to the table: the history and the card only read it.</summary>
    private async Task InsertFinishedAsync(
        Guid profile, Guid device, string entry, int classId, string obis, int index, DateTime requestedAtUtc)
    {
        (Guid runId, Guid itemId) = await CosemTestRuns.CreateItemAsync(factory.Services);

        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(
            """
            INSERT INTO cn.cosem_request
                (id, device_profile_id, dm_device_id, logical_device_name, task_run_id, task_run_item_id, operation, class_id,
                 obis, "index", catalog_entry, status, result_xml, requested_by_user_id, requested_at_utc, completed_at_utc)
            VALUES
                (@Id, @Profile, @Device, 'LDN-1', @RunId, @ItemId, 'get', @ClassId, @Obis, @Index, @Entry, 'succeeded',
                 '<Boolean Value="false" />', @User, @RequestedAt, @RequestedAt);
            """,
            new
            {
                Id = Guid.CreateVersion7(),
                Profile = profile,
                Device = device,
                RunId = runId,
                ItemId = itemId,
                ClassId = classId,
                Obis = obis,
                Index = index,
                Entry = entry,
                User = Guid.CreateVersion7(),
                RequestedAt = requestedAtUtc,
            });
    }

    private async Task ExecuteAsync(string sql, Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await connection.ExecuteAsync(sql, new { Id = id });
    }
}
