using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connector's own detail and edit pages for a device profile or a model profile are gone: the pages at their routes
/// send the browser to the DeviceManagement page that hosts the Connection panel, and the generated lists still link to them.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceCommunicationRedirectTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task Device_profile_detail_redirects_to_dm_device()
    {
        (Guid profile, Guid device) = await OpenProfileOnDeviceAsync();

        using HttpResponseMessage response = await GetAsync($"/dc/device-profiles/{profile}");

        AssertRedirect(response, $"/dm/devices/{device}");
    }

    [Fact]
    public async Task Device_profile_edit_redirects_to_dm_device()
    {
        (Guid profile, Guid device) = await OpenProfileOnDeviceAsync();

        using HttpResponseMessage response = await GetAsync($"/dc/device-profiles/{profile}/edit");

        AssertRedirect(response, $"/dm/devices/{device}");
    }

    [Fact]
    public async Task Model_profile_detail_redirects_to_dm_model()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        (Guid manufacturer, _, Guid model, _) =
            await DeviceProfileCommandTests.CreateNamedModelAsync(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        Guid profile = await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);

        using HttpResponseMessage response = await GetAsync($"/dc/device-model-profiles/{profile}");
        using HttpResponseMessage edit = await GetAsync($"/dc/device-model-profiles/{profile}/edit");

        AssertRedirect(response, $"/dm/manufacturers/{manufacturer}/models/{model}");
        AssertRedirect(edit, $"/dm/manufacturers/{manufacturer}/models/{model}");
    }

    [Fact]
    public async Task Model_profile_without_copy_row_redirects_to_list()
    {
        Guid profile;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            var opened = DeviceModelProfile.Open(new DeviceModelReference(Guid.CreateVersion7()), DeviceStandardCode.Generic);
            scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(opened);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
            profile = opened.Id.Value;
        }

        using HttpResponseMessage response = await GetAsync($"/dc/device-model-profiles/{profile}");
        Uri location = response.Headers.Location!;
        string target = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        string list = await factory.CreateClient().GetStringAsync(new Uri(target, UriKind.Relative));

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.StartsWith("/dc/device-model-profiles?", target, StringComparison.Ordinal);
        Assert.Contains(
            "Device Communication does not know this model&#x27;s manufacturer yet. Run Sync to fix it.",
            list.Replace("&#39;", "&#x27;", StringComparison.Ordinal),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Retired_profile_detail_is_not_found()
    {
        var commands = new DeviceProfileCommandTests(factory);
        (Guid profile, _) = await OpenProfileOnDeviceAsync();
        await commands.RetireProfileAsync(profile);

        using HttpResponseMessage response = await GetAsync($"/dc/device-profiles/{profile}");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Contains("Not found", html, StringComparison.Ordinal);
    }

    // The generated list's rows load after the first render, so a prerender holds none: the registry's route is what a row's
    // link is built from.
    [Fact]
    public void List_row_links_still_target_dc_detail_route()
    {
        AggregateViewRegistry views = factory.Services.GetRequiredService<AggregateViewRegistry>();
        var id = Guid.CreateVersion7();

        Assert.Equal($"/dc/device-profiles/{id}", views.For<DeviceProfile>().Routes.Detail!(id));
        Assert.Equal($"/dc/device-model-profiles/{id}", views.For<DeviceModelProfile>().Routes.Detail!(id));
    }

    private async Task<(Guid Profile, Guid Device)> OpenProfileOnDeviceAsync()
    {
        var commands = new DeviceProfileCommandTests(factory);
        Guid device = await commands.ReachableDeviceAsync();

        return (await commands.OpenProfileAsync(deviceId: device), device);
    }

    private async Task<HttpResponseMessage> GetAsync(string path)
    {
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        return await client.GetAsync(new Uri(path, UriKind.Relative));
    }

    private static void AssertRedirect(HttpResponseMessage response, string expected)
    {
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal(expected, response.Headers.Location.IsAbsoluteUri ? response.Headers.Location.AbsolutePath : response.Headers.Location.OriginalString);
    }
}
