using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile list prerenders, and the device profile's content shows in the Connection panel on DeviceManagement's
/// device page (whose keys read "Own", "From model" or "Not set", never a key, and whose Pending status names its reason). The
/// Connector's own detail and edit routes redirect to that page (<see cref="DeviceCommunicationRedirectTests"/>).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfilePageTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task List_Renders()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/dc/device-profiles");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Device profiles", html, StringComparison.Ordinal);
        // Sync is the list's collection task: a header action, not a link to a page of its own.
        Assert.Contains("Sync from Device Management", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/dc/device-profiles/sync", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevicePanel_ShowsOwnAndNotSet_AndNoKey()
    {
        DeviceProfileCommandTests commands = new(factory);
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        Guid device = await commands.ReachableDeviceAsync();
        Guid profile = await commands.OpenProfileAsync(new LogicalDeviceName(name), device);
        const string key = "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF";
        await commands.SetKeysAsync(profile, key, null, null);

        string html = await GetDevicePageAsync(device);

        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.Contains(">Own<", html, StringComparison.Ordinal);
        Assert.Contains(">Not set<", html, StringComparison.Ordinal);
        Assert.Contains("Last push counter", html, StringComparison.Ordinal);
        Assert.Contains("Last read", html, StringComparison.Ordinal);
        Assert.DoesNotContain(key, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DevicePanel_ShowsKeySourcesAndPendingReason()
    {
        // A Generic model holding only a default encryption key; the device holds its own authentication key and a title,
        // and no master key anywhere, so it is Pending for a missing key.
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        Guid device = await new DeviceProfileCommandTests(factory).ReachableDeviceAsync();
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            var modelId = new DeviceModelReference(Guid.CreateVersion7());
            var model = DeviceModelProfile.Open(modelId, DeviceStandardCode.Generic);
            model.SetDefaultKeys(NewKey(), null, null);
            scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
            var opened = DeviceProfile.Open(new DeviceReference(device), modelId, new LogicalDeviceName(name));
            opened.EnterSystemTitle(new SystemTitle(RandomNumberGenerator.GetBytes(SystemTitle.Length)));
            opened.SetKeys(null, NewKey(), null, model);
            scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(opened);
            await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
        }

        string html = await GetDevicePageAsync(device);

        Assert.Contains(">From model<", html, StringComparison.Ordinal);
        Assert.Contains(">Own<", html, StringComparison.Ordinal);
        Assert.Contains(">Not set<", html, StringComparison.Ordinal);
        Assert.Contains("A key is missing", html, StringComparison.Ordinal);
        Assert.Contains(">Generic<", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_Redirects_AndTheSyncPageIsGone()
    {
        Guid profile = await new DeviceProfileCommandTests(factory).OpenProfileAsync();
        using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        HttpResponseMessage edit = await client.GetAsync(new Uri($"/dc/device-profiles/{profile}/edit", UriKind.Relative));
        HttpResponseMessage sync = await client.GetAsync(new Uri("/dc/device-profiles/sync", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Found, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, sync.StatusCode);
    }

    /// <summary>DeviceManagement's device page, which hosts the Connection panel, as the development user sees it.</summary>
    private async Task<string> GetDevicePageAsync(Guid device) =>
        WebUtility.HtmlDecode(await factory.CreateClient().GetStringAsync(new Uri($"/dm/devices/{device}", UriKind.Relative)));

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));
}
