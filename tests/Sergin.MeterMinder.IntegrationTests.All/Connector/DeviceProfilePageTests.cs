using System.Net;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device profile pages prerender: the list, the detail (whose key fields read "Set" or "Not set", never a key), the
/// edit form and the Open missing profiles page.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfilePageTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task List_Renders()
    {
        HttpClient client = factory.CreateClient();

        HttpResponseMessage response = await client.GetAsync("/cn/device-profiles");
        string html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Device profiles", html, StringComparison.Ordinal);
        Assert.Contains("/cn/device-profiles/open-missing", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_ShowsSetAndNotSet_AndNoKey()
    {
        DeviceProfileCommandTests commands = new(factory);
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        Guid profile = await commands.OpenProfileAsync(new LogicalDeviceName(name));
        const string key = "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF";
        await commands.SetKeysAsync(profile, key, null, null);
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/cn/device-profiles/{profile}");

        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.Contains(">Set<", html, StringComparison.Ordinal);
        Assert.Contains(">Not set<", html, StringComparison.Ordinal);
        Assert.Contains("Highest push counter", html, StringComparison.Ordinal);
        Assert.Contains("Last read", html, StringComparison.Ordinal);
        Assert.DoesNotContain(key, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EditAndOpenMissing_Render()
    {
        Guid profile = await new DeviceProfileCommandTests(factory).OpenProfileAsync();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage edit = await client.GetAsync($"/cn/device-profiles/{profile}/edit");
        HttpResponseMessage openMissing = await client.GetAsync("/cn/device-profiles/open-missing");

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, openMissing.StatusCode);
        Assert.Contains("Open missing profiles", await openMissing.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
