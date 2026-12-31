using System.Security.Cryptography;
using ErrorOr;
using Microsoft.Extensions.DependencyInjection;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetList;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile list reads the copy of DeviceManagement's names: each row shows the device's id text and its model
/// and manufacturer, searches and sorts by them, and still lists a profile whose device or model the copy lacks, with DM's
/// id as the text and no model. Profiles open through the real path: a device created in DM, its event relayed to dc.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceProfileListTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public async Task List_ShowsTheDeviceIdTextAndModel()
    {
        Fleet fleet = await FleetAsync(1);

        GetDeviceProfileListItem item = Assert.Single(await ListAsync(fleet.ModelName));

        Assert.Equal(fleet.DeviceTexts[0], item.DeviceIdText);
        Assert.Equal(fleet.ModelName, item.ModelName);
        Assert.Equal(fleet.ManufacturerName, item.ManufacturerName);
    }

    [Fact]
    public async Task List_SearchesByModelName()
    {
        Fleet fleet = await FleetAsync(1);

        IReadOnlyCollection<GetDeviceProfileListItem> found = await ListAsync(fleet.ModelName);

        Assert.Equal(fleet.DeviceTexts[0], Assert.Single(found).DeviceIdText);
    }

    [Fact]
    public async Task List_SortsByDeviceIdText()
    {
        Fleet fleet = await FleetAsync(2, ["b-device", "a-device"]);

        IReadOnlyCollection<GetDeviceProfileListItem> sorted = await ListAsync(
            fleet.ModelName, Sorting.Create("""[{"id":"deviceIdText","desc":false}]"""));

        Assert.Equal([.. fleet.DeviceTexts.Order(StringComparer.Ordinal)], sorted.Select(item => item.DeviceIdText).ToArray());
    }

    [Fact]
    public async Task ProfileWithoutACopy_ShowsTheDeviceManagementId()
    {
        Fleet fleet = await FleetAsync(1);
        await Commands.ExecuteAsync("DELETE FROM dc.device WHERE device_id = @device;", ("device", fleet.Devices[0]));

        GetDeviceProfileListItem item = Assert.Single(await ListAsync(fleet.Devices[0].ToString()));

        Assert.Equal(fleet.Devices[0].ToString(), item.DeviceIdText);
        Assert.Null(item.ModelName);
    }

    [Fact]
    public async Task ProfileWhoseModelIsNotCopied_IsStillListed()
    {
        Fleet fleet = await FleetAsync(1);
        await Commands.ExecuteAsync("DELETE FROM dc.device_model WHERE device_model_id = @model;", ("model", fleet.Model));

        GetDeviceProfileListItem item = Assert.Single(await ListAsync(fleet.DeviceTexts[0]));

        Assert.Null(item.ModelName);
        Assert.Null(item.ManufacturerName);
    }

    // The list shows what the device uses, as the detail does: the effective connection profile (own, else the model's, else
    // the default) with where it comes from, and where each key comes from.
    [Fact]
    public async Task List_ShowsTheEffectiveConnectionProfileAndKeySources()
    {
        Fleet fromModel = await FleetAsync(1);
        (Guid connectionProfile, string connectionProfileName) = await CreateConnectionProfileAsync();
        await ChangeModelProfileAsync(fromModel.Model, model =>
        {
            model.Update(DeviceStandardCode.Generic, new ConnectionProfileId(connectionProfile));
            model.SetDefaultKeys(new DeviceKey(RandomNumberGenerator.GetBytes(DeviceKey.Length)), null, null);
        });
        Fleet fromDefault = await FleetAsync(1);
        string defaultName = await DefaultConnectionProfileNameAsync();

        GetDeviceProfileListItem inherits = Assert.Single(await ListAsync(fromModel.ModelName));
        GetDeviceProfileListItem defaulted = Assert.Single(await ListAsync(fromDefault.ModelName));

        Assert.Equal(connectionProfileName, inherits.ConnectionProfileName);
        Assert.Equal(ValueSource.FromModel, inherits.ConnectionProfileSource);
        Assert.Equal(ValueSource.FromModel, inherits.EncryptionKeySource);
        Assert.Equal(ValueSource.NotSet, inherits.AuthenticationKeySource);
        Assert.Equal(ValueSource.NotSet, inherits.MasterKeySource);
        Assert.Equal(defaultName, defaulted.ConnectionProfileName);
        Assert.Equal(ValueSource.Default, defaulted.ConnectionProfileSource);
        Assert.Equal(ValueSource.NotSet, defaulted.EncryptionKeySource);
    }

    private async Task<(Guid Id, string Name)> CreateConnectionProfileAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        Guid id = await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: false);
        ErrorOr<ConnectionProfileQueryResponse> loaded = await dispatcher.SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return (id, loaded.Value.Name);
    }

    private async Task<string> DefaultConnectionProfileNameAsync()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ConnectionProfile found = await scope.ServiceProvider.GetRequiredService<IConnectionProfileRepository>().GetDefaultAsync()
            ?? throw new InvalidOperationException("No default connection profile.");

        return found.Name.Value;
    }

    private async Task ChangeModelProfileAsync(Guid model, Action<DeviceModelProfile> change)
    {
        await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model);
        using IServiceScope scope = factory.Services.CreateScope();
        DeviceModelProfile profile = (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model)))!;
        change(profile);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private DeviceProfileCommandTests Commands => new(factory);

    private async Task<IReadOnlyCollection<GetDeviceProfileListItem>> ListAsync(string term, Sorting? sorting = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<ListQueryResponse<GetDeviceProfileListItem>> listed = await dispatcher.SendAsync(
            new GetDeviceProfileListQueryCommand(Paggination.Create(50, 1), new Term(term), sorting: sorting));

        Assert.False(listed.IsError, listed.IsError ? listed.FirstError.Description : string.Empty);
        return listed.Value.Data;
    }

    /// <summary>A model of its own and <paramref name="count"/> devices on it, each with its profile open.</summary>
    private async Task<Fleet> FleetAsync(int count, IReadOnlyList<string>? prefixes = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        await DeviceProfileCommandTests.CreateSettingsAsync(dispatcher, isDefault: true);
        (_, string manufacturerName, Guid model, string modelName) = await DeviceProfileCommandTests.CreateNamedModelAsync(dispatcher);

        List<Guid> devices = [];
        List<string> texts = [];

        for (int i = 0; i < count; i++)
        {
            string text = $"{prefixes?[i] ?? "device"}-{Guid.CreateVersion7()}";
            Guid device = await DeviceProfileCommandTests.CreateDeviceAsync(dispatcher, model, text);
            await Commands.WaitForLiveProfileAsync(device);
            devices.Add(device);
            texts.Add(text);
        }

        return new Fleet(model, modelName, manufacturerName, devices, texts);
    }

    private sealed record Fleet(Guid Model, string ModelName, string ManufacturerName, IReadOnlyList<Guid> Devices, IReadOnlyList<string> DeviceTexts);
}
