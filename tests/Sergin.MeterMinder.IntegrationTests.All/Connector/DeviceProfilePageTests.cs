using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.Connector.Application;
using Sergin.MeterMinder.Connector.Domain.ConnectionProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceProfiles;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// The device profile pages prerender: the list, the detail (whose keys read "Own", "From model" or "Not set", never a key,
/// and whose Pending status names its reason), the edit form and the Sync from Device Management page.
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
        // Sync is the list's collection task: a header action, not a link to a page of its own.
        Assert.Contains("Sync from Device Management", html, StringComparison.Ordinal);
        Assert.DoesNotContain("/cn/device-profiles/sync", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_ShowsOwnAndNotSet_AndNoKey()
    {
        DeviceProfileCommandTests commands = new(factory);
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        Guid profile = await commands.OpenProfileAsync(new LogicalDeviceName(name));
        const string key = "A0A1A2A3A4A5A6A7A8A9AAABACADAEAF";
        await commands.SetKeysAsync(profile, key, null, null);
        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/cn/device-profiles/{profile}");

        Assert.Contains(name, html, StringComparison.Ordinal);
        Assert.Contains(">Own<", html, StringComparison.Ordinal);
        Assert.Contains(">Not set<", html, StringComparison.Ordinal);
        Assert.Contains("Highest push counter", html, StringComparison.Ordinal);
        Assert.Contains("Last read", html, StringComparison.Ordinal);
        Assert.DoesNotContain(key, html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Detail_ShowsKeySourcesAndPendingReason()
    {
        // A Generic model holding only a default encryption key; the device holds its own authentication key and a title,
        // and no master key anywhere, so it is Pending for a missing key.
        string name = DeviceProfileCommandTests.UniqueFid2Name();
        Guid profile;
        using (IServiceScope scope = factory.Services.CreateScope())
        {
            var modelId = new DeviceModelReference(Guid.CreateVersion7());
            var model = DeviceModelProfile.Open(modelId, DeviceStandardCode.Generic);
            model.SetDefaultKeys(NewKey(), null, null);
            scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>().Insert(model);
            var opened = DeviceProfile.Open(new DeviceReference(Guid.CreateVersion7()), modelId, new LogicalDeviceName(name));
            opened.EnterSystemTitle(new SystemTitle(RandomNumberGenerator.GetBytes(SystemTitle.Length)));
            opened.SetKeys(null, NewKey(), null, model);
            scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().Insert(opened);
            await scope.ServiceProvider.GetRequiredService<IConnectorUnitOfWork>().SaveChangesAsync();
            profile = opened.Id.Value;
        }

        HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync($"/cn/device-profiles/{profile}");

        Assert.Contains(">From model<", html, StringComparison.Ordinal);
        Assert.Contains(">Own<", html, StringComparison.Ordinal);
        Assert.Contains(">Not set<", html, StringComparison.Ordinal);
        Assert.Contains("A key is missing", html, StringComparison.Ordinal);
        Assert.Contains(">Generic<", html, StringComparison.Ordinal);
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
    public async Task Edit_Renders_AndTheSyncPageIsGone()
    {
        Guid profile = await new DeviceProfileCommandTests(factory).OpenProfileAsync();
        HttpClient client = factory.CreateClient();

        HttpResponseMessage edit = await client.GetAsync($"/cn/device-profiles/{profile}/edit");
        HttpResponseMessage sync = await client.GetAsync("/cn/device-profiles/sync");

        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, sync.StatusCode);
    }

    private static DeviceKey NewKey() => new(RandomNumberGenerator.GetBytes(DeviceKey.Length));
}
