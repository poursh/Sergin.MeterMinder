using System.Data.Common;
using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views.Parts;
using Sergin.SharedKernel.Infrastracture.Data;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile list as the firmware page's links open it: <c>/dc/device-profiles?firmware={guid}</c>, with an optional
/// <c>&amp;differs=true</c>, with the filters already applied and their chips named. The table loads after the first render, so
/// the rows and chips are read from the list rendered in process, not from a prerender.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileListPageTests(SerginWebApiFactory<Program> factory)
{
    private readonly DeviceProfileCommandTests commands = new(factory);

    [Fact]
    public async Task List_shows_the_object_list_state()
    {
        Fleet fleet = await FleetAsync();

        string html = await ListAsync(DeviceProfileListLink.To(fleet.Firmware));

        Assert.Contains("Object list", html, StringComparison.Ordinal);
        Assert.Contains("Differs", html, StringComparison.Ordinal);
        Assert.Contains("Matches", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Link_filters_by_firmware_and_differs()
    {
        Fleet fleet = await FleetAsync();

        string both = await ListAsync(DeviceProfileListLink.To(fleet.Firmware, differsOnly: true));
        string firmwareOnly = await ListAsync(DeviceProfileListLink.To(fleet.Firmware));

        Assert.Contains(fleet.Differs, both, StringComparison.Ordinal);
        Assert.DoesNotContain(fleet.Matches, both, StringComparison.Ordinal);
        Assert.Contains($"Firmware: {fleet.ModelName} · 1.1.0", both, StringComparison.Ordinal);
        Assert.Contains("Object list differs: Yes", both, StringComparison.Ordinal);
        Assert.Contains(fleet.Differs, firmwareOnly, StringComparison.Ordinal);
        Assert.Contains(fleet.Matches, firmwareOnly, StringComparison.Ordinal);
        Assert.DoesNotContain("Object list differs: Yes", firmwareOnly, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Link_with_an_unknown_firmware_shows_no_rows_and_does_not_fail()
    {
        Fleet fleet = await FleetAsync();
        var unknown = Guid.CreateVersion7();

        string html = await ListAsync(DeviceProfileListLink.To(unknown));

        Assert.Contains($"Firmware: {unknown}", html, StringComparison.Ordinal);
        Assert.DoesNotContain(fleet.Differs, html, StringComparison.Ordinal);
        Assert.DoesNotContain(fleet.Matches, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Link_with_a_malformed_firmware_shows_the_whole_list()
    {
        await FleetAsync();

        // The page itself, as a browser's first request: a malformed id must not fail it.
        using HttpClient client = factory.CreateClient();
        HttpResponseMessage response = await client.GetAsync(new Uri($"{DeviceProfileListLink.Path}?firmware=not-a-guid&differs=true", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        string html = await ListAsync($"{DeviceProfileListLink.Path}?firmware=not-a-guid");

        // No chip, and rows: every other test's profiles are in the table too, so no row of the fleet is named.
        Assert.DoesNotContain("Firmware: ", html, StringComparison.Ordinal);
        Assert.Contains("mud-link", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Navigating_on_the_same_route_computes_the_filters_again()
    {
        Fleet fleet = await FleetAsync();
        Fleet other = await FleetAsync();
        await using LiveDeviceProfileListPage page = await LiveDeviceProfileListPage.OpenAsync(factory.Services, DeviceProfileListLink.To(fleet.Firmware));
        await page.UntilAsync(html => html.Contains($"Firmware: {fleet.ModelName} · 1.1.0", StringComparison.Ordinal), "the first firmware's chip");

        // The menu entry: the same page, no query. The old filter must go.
        await page.NavigateAsync(DeviceProfileListLink.Path);
        string cleared = await page.UntilAsync(html => !html.Contains("Firmware: ", StringComparison.Ordinal), "the list without the firmware filter");
        Assert.DoesNotContain("Object list differs: Yes", cleared, StringComparison.Ordinal);

        // A link to another firmware: the new one, not the old.
        await page.NavigateAsync(DeviceProfileListLink.To(other.Firmware, differsOnly: true));
        string moved = await page.UntilAsync(
            html => html.Contains($"Firmware: {other.ModelName} · 1.1.0", StringComparison.Ordinal), "the other firmware's chip");
        Assert.DoesNotContain($"Firmware: {fleet.ModelName}", moved, StringComparison.Ordinal);
        Assert.Contains("Object list differs: Yes", moved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_slow_lookup_of_an_earlier_link_does_not_overwrite_the_later_filters()
    {
        Fleet first = await FleetAsync();
        Fleet second = await FleetAsync();
        await using LiveDeviceProfileListPage page = await LiveDeviceProfileListPage.OpenAsync(factory.Services, DeviceProfileListLink.Path);
        LiveDeviceProfileListPage.Gate slow = page.HoldNextLookup();

        // The first link's lookup is slow; the second link is followed meanwhile and shows its filters.
        await page.NavigateAsync(DeviceProfileListLink.To(first.Firmware));
        await slow.Held;
        await page.NavigateAsync(DeviceProfileListLink.To(second.Firmware));
        await page.UntilAsync(html => html.Contains($"Firmware: {second.ModelName} · 1.1.0", StringComparison.Ordinal), "the second firmware's chip");

        // The first lookup ends last.
        slow.Release();
        await slow.Finished;
        await Task.Delay(300);
        string html = await page.HtmlAsync();

        Assert.Contains($"Firmware: {second.ModelName} · 1.1.0", html, StringComparison.Ordinal);
        Assert.DoesNotContain($"Firmware: {first.ModelName}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rerender_with_the_same_query_does_not_rebuild_the_list()
    {
        Fleet fleet = await FleetAsync();
        await using LiveDeviceProfileListPage page = await LiveDeviceProfileListPage.OpenAsync(factory.Services, DeviceProfileListLink.To(fleet.Firmware));

        // The rows load after the first render, which this host never reaches: the chip is what shows the filter.
        await page.UntilAsync(html => html.Contains($"Firmware: {fleet.ModelName} · 1.1.0", StringComparison.Ordinal), "the firmware chip");
        int sent = page.Sent;

        await page.RerenderAsync();
        await page.RerenderAsync();
        string html = await page.HtmlAsync();

        // A list built again would read its rows again, and the filters would be worked out again.
        Assert.Equal(sent, page.Sent);
        Assert.Contains($"Firmware: {fleet.ModelName} · 1.1.0", html, StringComparison.Ordinal);
    }

    // The table loads after the first render, which a prerender never reaches, so the list is rendered in process: the filters
    // the link opens it with (through the page's own DeviceProfileListLink), then the table's first load.
    private async Task<string> ListAsync(string link)
    {
        var uri = new Uri(new Uri("http://localhost"), link);
        System.Collections.Specialized.NameValueCollection query = System.Web.HttpUtility.ParseQueryString(uri.Query);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>()).Initialize("http://localhost/", uri.ToString());
        IReadOnlyList<InitialListFilter> filters = await DeviceProfileListLink.FiltersAsync(
            scope.ServiceProvider.GetRequiredService<ISerginDispatcher>(),
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>(),
            query["firmware"],
            query["differs"]);
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        string html = string.Empty;

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            ListHost.Body = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<ListHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(ListHost.Filters)] = filters }));
            await ListHost.Body!.ReloadAsync();
            html = WebUtility.HtmlDecode(root.ToHtmlString());
        });

        return html;
    }

    /// <summary>The generated table of the device profiles, with the filters a link opens it with.</summary>
    private sealed class ListHost : ComponentBase
    {
        public static GeneratedListBody<GetDeviceProfileListItem>? Body { get; set; }

        [Parameter]
        public IReadOnlyList<InitialListFilter> Filters { get; set; } = [];

        [Inject]
        private AggregateViewRegistry Views { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<GeneratedListBody<GetDeviceProfileListItem>>(1);
            builder.AddComponentParameter(2, nameof(GeneratedListBody<GetDeviceProfileListItem>.Model), Views.For<DeviceProfile>());
            builder.AddComponentParameter(3, nameof(GeneratedListBody<GetDeviceProfileListItem>.InitialFilters), Filters);
            builder.AddComponentReferenceCapture(4, instance => Body = (GeneratedListBody<GetDeviceProfileListItem>)instance);
            builder.CloseComponent();
        }
    }

    private sealed record Fleet(Guid Firmware, string ModelName, string Differs, string Matches);

    /// <summary>One model, one firmware 1.1.0 whose list is the clock; a device that matches it and a device that differs.</summary>
    private async Task<Fleet> FleetAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        (_, _, Guid model, string modelName) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);
        var firmware = Guid.CreateVersion7();
        await ExecuteAsync(
            "INSERT INTO dc.firmware_version (firmware_version_id, device_model_id, version, source_occurred_at_utc) VALUES (@firmware, @model, '1.1.0', now());",
            new { firmware, model });
        await ExecuteAsync(
            "INSERT INTO dc.firmware_object_list (firmware_version_id, source, created_at_utc, created_by, row_version) VALUES (@firmware, 'Manual', now(), gen_random_uuid(), gen_random_uuid());",
            new { firmware });
        await ExecuteAsync(
            "INSERT INTO dc.firmware_cosem_object (firmware_version_id, class_id, obis, version, created_at_utc, created_by) VALUES (@firmware, 8, '0-0:1.0.0.255', 0, now(), gen_random_uuid());",
            new { firmware });

        string matches = await DeviceAsync(dispatcher, model, firmware, classId: 8, obis: "0-0:1.0.0.255");
        string differs = await DeviceAsync(dispatcher, model, firmware, classId: 3, obis: "1-0:1.8.0.255");

        return new Fleet(firmware, modelName, differs, matches);
    }

    private async Task<string> DeviceAsync(ISerginDispatcher dispatcher, Guid model, Guid firmware, int classId, string obis)
    {
        string text = $"device-{Guid.CreateVersion7()}";
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, text);
        Guid profile = (await commands.WaitForLiveProfileAsync(device)).Id.Value;
        await ExecuteAsync("UPDATE dc.device_profile SET expected_firmware_id = @firmware WHERE id = @profile;", new { firmware, profile });
        await ExecuteAsync(
            "INSERT INTO dc.device_object_list_read (device_profile_id, read_at_utc, object_count) VALUES (@profile, now(), 1);",
            new { profile });
        await ExecuteAsync(
            """
            INSERT INTO dc.cosem_object (device_profile_id, class_id, version, obis, attribute_access, method_access, read_at_utc)
            VALUES (@profile, @classId, 0, @obis, '[]'::jsonb, '[]'::jsonb, now());
            """,
            new { profile, classId, obis });

        return text;
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();

        await Dapper.SqlMapper.ExecuteAsync(connection, sql, parameters);
    }
}
