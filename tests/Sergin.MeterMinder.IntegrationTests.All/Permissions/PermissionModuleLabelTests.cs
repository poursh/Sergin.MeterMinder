using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Sergin.Administration.UserAccess.Presentation.Blazor.Roles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor;
using Sergin.MeterMinder.IntegrationTests.All.Localization;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Modules;

namespace Sergin.MeterMinder.IntegrationTests.All.Permissions;

/// <summary>
/// A module's subheader on the role pages (<see cref="PermissionLabels.Module"/>): the module's drawer group title, in
/// the caller's culture; the platform's own heading for the <c>sys</c> schema; the schema itself for a module this host
/// shows no group for — never a raw resource key. The pickers show one subheader per drawer group
/// (<see cref="PermissionLabels.Sections"/>), so modules sharing a group, like UserAccess and Settings under
/// Administration, appear under one heading with every aggregate of both beneath it.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class PermissionModuleLabelTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public void Module_ForAModuleSchema_IsItsGroupTitle()
    {
        using CultureScope culture = new("en");

        Assert.Equal(DeviceManagementUiTexts.MenuTitle.Default, Module(factory, "dm"));
    }

    [Fact]
    public async Task Module_ForAModuleSchema_IsTranslated()
    {
        TestTranslationStore store = new();
        store.Set("de", DeviceManagementUiTexts.MenuTitle.Key.Value, "Geräteverwaltung", DeviceManagementUiTexts.MenuTitle.Default);

        using WebApplicationFactory<Program> host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<ITranslationStore>(store)));
        await host.Services.GetRequiredService<ITranslationCache>().EnsureLoadedAsync("de", CancellationToken.None);

        using CultureScope culture = new("de");

        Assert.Equal("Geräteverwaltung", Module(host, "dm"));
    }

    [Fact]
    public void Module_ForThePlatform_IsThePlatformHeading()
    {
        using CultureScope culture = new("en");

        Assert.Equal(RoleUiTexts.PlatformModule.Default, Module(factory, "sys"));
    }

    [Fact]
    public void Module_ForAnUnknownSchema_IsTheSchema()
    {
        using CultureScope culture = new("en");

        Assert.Equal("zz", Module(factory, "zz"));
    }

    [Fact]
    public void Sections_SharedNavGroup_IsOneHeadingHoldingEveryModulesAggregates()
    {
        using CultureScope culture = new("en");
        using IServiceScope scope = factory.Services.CreateScope();

        IReadOnlyList<PermissionPickerSection> sections = PermissionLabels.Sections(
            scope.ServiceProvider.GetRequiredService<PermissionCatalog>(),
            scope.ServiceProvider.GetRequiredService<SerginUiModuleCatalog>(),
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>());

        PermissionPickerSection administration = Assert.Single(sections, section => section.Title == "Administration");

        Assert.Contains(administration.Groups, group => group.Permissions.All(permission => permission.Schema == "ua"));
        Assert.Contains(administration.Groups, group => group.Permissions.All(permission => permission.Schema == "st"));

        // Drawer order: Device Management (100), Connector (110), Administration (200), then the platform's own heading.
        Assert.Equal(
            [DeviceManagementUiTexts.MenuTitle.Default, DeviceCommunicationUiTexts.MenuTitle.Default, "Administration", RoleUiTexts.PlatformModule.Default],
            sections.Select(section => section.Title));
    }

    [Theory]
    [InlineData("/ua/scopes/01920000-0000-7000-8000-0000000000b1/roles/new")]
    [InlineData("/ua/scopes/01920000-0000-7000-8000-0000000000b1/roles/01920000-0000-7000-8000-0000000000a2")]
    public async Task RolePages_ShowNoRawLocalizerKey(string path)
    {
        using HttpClient client = factory.CreateClient();

        string html = await client.GetStringAsync(new Uri(path, UriKind.Relative));

        Assert.DoesNotContain("Permissions.", html, StringComparison.Ordinal);
    }

    private static string Module(WebApplicationFactory<Program> host, string schema)
    {
        using IServiceScope scope = host.Services.CreateScope();

        return PermissionLabels.Module(
            scope.ServiceProvider.GetRequiredService<SerginUiModuleCatalog>(),
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>(),
            schema);
    }
}
