using System.Reflection;
using ErrorOr;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Set keys dialog under a concurrent change: every accepted push bumps the profile's version, so a dialog opened at
/// an older version is refused as stale once, reads the version again, keeps what was typed and succeeds on the next save.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class SetKeysDialogTests(SerginWebApiFactory<Program> factory)
{
    private const string KeyA = "000102030405060708090A0B0C0D0E0F";
    private const string KeyB = "101112131415161718191A1B1C1D1E1F";
    private const string KeyC = "202122232425262728292A2B2C2D2E2F";

    [Fact]
    public async Task Save_AfterAConcurrentVersionBump_IsStaleOnce_ThenSucceedsAtTheRefreshedVersion()
    {
        var commands = new DeviceProfileCommandTests(factory);
        Guid profile = await commands.OpenProfileAsync();
        await commands.SetKeysAsync(profile, KeyA, null, null);

        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceProfileQueryResponse>> opened =
            await dispatcher.SendVersionedAsync(new GetDeviceProfileByIdQueryCommand(new DeviceProfileId(profile)));
        Assert.False(opened.IsError);

        // Something else (a push, another operator) moves the record while the dialog is open.
        await commands.SetKeysAsync(profile, KeyB, null, null);

        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dc/device-profiles/{profile}");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ProviderHost>(ParameterView.Empty);
            IDialogReference reference = await scope.ServiceProvider.GetRequiredService<IDialogService>().ShowAsync<SetKeysDialog>(
                "Set keys",
                new DialogParameters<SetKeysDialog>
                {
                    { dialog => dialog.Id, profile },
                    { dialog => dialog.Version, opened.Value.Version },
                });
            var dialog = (SetKeysDialog)reference.Dialog!;
            typeof(SetKeysDialog).GetField("encryption", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(dialog, KeyC);

            await dialog.SaveAsync();

            Assert.False(reference.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.NotEqual(opened.Value.Version, dialog.HeldVersion);

            await dialog.SaveAsync();

            DialogResult? result = await reference.Result;
            Assert.False(result!.Canceled);
        });

        DeviceProfile stored = await commands.LoadAsync(profile);
        Assert.Equal(Convert.FromHexString(KeyC), stored.EncryptionKey!.Value);
    }

    private sealed class ProviderHost : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
        }
    }
}
