using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device profile pages prerender: the list, the detail (whose key fields read "Set" or "Not set", never a key), the
/// edit form and the Sync from Device Management page.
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
        Assert.Contains("/cn/device-profiles/sync", html, StringComparison.Ordinal);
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
    public async Task Detail_TitleIsTheDeviceIdText()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        DeviceProfileCommandTests commands = new(factory);
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        Guid model = await DeviceProfileCommandTests.CreateModelAsync(dispatcher);
        string text = $"titled-{Guid.CreateVersion7()}";
        Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, text);
        DeviceProfile profile = await commands.WaitForLiveProfileAsync(device);
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/cn/device-profiles/{profile.Id.Value}");

        // The generated detail's <title> is the aggregate's name; the record's title is the trail's tail and the fields'
        // heading.
        Assert.Contains($"aria-current=\"page\">{text}", html, StringComparison.Ordinal);
        Assert.Contains($"<h5 class=\"mud-typography mud-typography-h5 mb-3\">{text}", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditAndSync_Render()
    {
        Guid profile = await new DeviceProfileCommandTests(factory).OpenProfileAsync();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage edit = await client.GetAsync($"/cn/device-profiles/{profile}/edit");
        HttpResponseMessage sync = await client.GetAsync("/cn/device-profiles/sync");

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, sync.StatusCode);
        Assert.Contains("Sync from Device Management", await sync.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
