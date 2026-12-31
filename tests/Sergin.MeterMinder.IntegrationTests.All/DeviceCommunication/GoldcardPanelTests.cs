using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.SetPassword;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceModelProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceModelProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceProfiles;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Fid2;
using Sergin.MeterMinder.DeviceCommunication.Integrations.Goldcard;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceModelProfiles.Components;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Components;
using Sergin.MeterMinder.DeviceManagement.Application.Configurations.Manufacturers;
using Sergin.MeterMinder.DeviceManagement.Domain.Manufacturers.DeviceModels;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain.Securities;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Device = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.Device;
using World = Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication.GatewayConnectionPanelTests.World;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The Connection panels of a Goldcard DCU, its model and the meters behind it: a password in place of the keys, one request at a
/// time, and a meter's address typed as its number. The same panels of other devices show none of it.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class GoldcardPanelTests(SerginWebApiFactory<Program> factory)
{
    private const string OwnPassword = "own secret-1";
    private const string ModelPassword = "model secret-2";
    private const string MeterNumber = "175800006421";
    private const string MeterNumberBytes = "313735383030303036343231";
    private const string BinaryAddress = "00989A69";
    private const string NoKeysNeeded = "The DCU signs in to this meter. No keys are needed here.";
    private const string NumberRefused = "Enter 1 to 32 characters in ASCII.";

    private static readonly string[] refusedNumbers = ["", " ", "\u06F1\u06F2\u06F3", "12\t34", new string('1', 33)];

    private readonly DeviceProfileCommandTests commands = new(factory);
    private readonly GatewayConnectionPanelTests gateways = new(factory);

    [Fact]
    public async Task Dcu_panel_shows_password_and_its_source_and_no_keys_title_or_push_counter()
    {
        (World world, Device dcu) = await DcuAsync();

        // Left from before the model followed the standard.
        await commands.SetKeysAsync(dcu.Profile, DeviceProfileCommandTests.KeyA, null, null);

        string none = await PanelAsync(dcu);
        Assert.Equal(["Password", "Not set", "Not set"], GatewayConnectionPanelTests.RowOf(none, "Password"));
        Assert.Contains("Set password", none, StringComparison.Ordinal);
        Assert.DoesNotContain("Clear password", none, StringComparison.Ordinal);

        foreach (string absent in new[]
        {
            "System title", "Encryption key", "Authentication key", "Master key", "Last push counter", "Set keys", "Clear encryption key", NoKeysNeeded,
        })
        {
            Assert.DoesNotContain(absent, none, StringComparison.Ordinal);
        }

        await SetModelPasswordAsync(world.GatewayModel);
        string inherited = await PanelAsync(dcu);
        Assert.Equal(["Password", "Set", "From model"], GatewayConnectionPanelTests.RowOf(inherited, "Password"));
        Assert.DoesNotContain("Clear password", inherited, StringComparison.Ordinal);

        await ChangeAsync(dcu, profile => profile.SetPassword(new DevicePassword(OwnPassword)));
        string own = await PanelAsync(dcu);
        Assert.Equal(["Password", "Set", "Own"], GatewayConnectionPanelTests.RowOf(own, "Password"));
        Assert.Contains("Clear password", own, StringComparison.Ordinal);
        Assert.DoesNotContain(OwnPassword, own, StringComparison.Ordinal);
        Assert.DoesNotContain(ModelPassword, own, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dcu_panel_says_one_request_at_a_time_whatever_the_profile_says()
    {
        (_, Device dcu) = await DcuAsync();
        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET connection_profile_id = @connection WHERE id = @profile;",
            ("connection", await gateways.ConnectionProfileAsync(limit: 4)),
            ("profile", dcu.Profile));

        Assert.Equal(
            ["Meters served at once", "1 (fixed for this kind of DCU)", string.Empty],
            GatewayConnectionPanelTests.RowOf(await PanelAsync(dcu), "Meters served at once"));
    }

    [Fact]
    public async Task Meter_behind_it_shows_the_no_keys_text_and_no_key_buttons()
    {
        (World world, Device dcu) = await DcuAsync();
        Device meter = await gateways.MeterAsync(world, "meter", dcu);
        await commands.SetKeysAsync(meter.Profile, DeviceProfileCommandTests.KeyA, null, null);
        await gateways.SetAddressAsync(meter, 0, MeterNumberBytes);

        string html = await PanelAsync(meter);

        Assert.Contains(NoKeysNeeded, html, StringComparison.Ordinal);
        Assert.Contains("System title", html, StringComparison.Ordinal);
        Assert.Equal(
            ["Meter number", $"{MeterNumber}Bytes sent: {MeterNumberBytes}", "Own"], GatewayConnectionPanelTests.RowOf(html, "Meter number"));

        foreach (string absent in new[] { "Encryption key", "Authentication key", "Master key", "Set keys", "Clear encryption key", "Set password" })
        {
            Assert.DoesNotContain(absent, html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Fid2_panel_is_unchanged()
    {
        World world = await gateways.WorldAsync();
        await FollowAsync(world.GatewayModel, Fid2Standard.StandardCode);
        Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await gateways.MeterAsync(world, "meter", gateway);
        await commands.SetKeysAsync(gateway.Profile, DeviceProfileCommandTests.KeyA, null, null);
        await commands.ExecuteAsync(
            "UPDATE dc.device_profile SET connection_profile_id = @connection WHERE id = @profile;",
            ("connection", await gateways.ConnectionProfileAsync(limit: 1)),
            ("profile", gateway.Profile));
        await gateways.SetAddressAsync(meter, 0, MeterNumberBytes);

        string gatewayHtml = await PanelAsync(gateway);
        string meterHtml = await PanelAsync(meter);

        Assert.Equal(["Encryption key", "Set", "Own"], GatewayConnectionPanelTests.RowOf(gatewayHtml, "Encryption key"));
        Assert.Contains("Clear encryption key", gatewayHtml, StringComparison.Ordinal);
        Assert.Contains("(one after another)", gatewayHtml, StringComparison.Ordinal);
        Assert.Equal(["Physical address", MeterNumberBytes, "Own"], GatewayConnectionPanelTests.RowOf(meterHtml, "Physical address"));
        Assert.Equal(
            [meter.IdText, "0", MeterNumberBytes, "Pending", "Change address"],
            GatewayConnectionPanelTests.RowOf(GatewayConnectionPanelTests.AddressListOf(gatewayHtml), meter.IdText));

        foreach (string html in new[] { gatewayHtml, meterHtml })
        {
            foreach (string shown in new[] { "System title", "Encryption key", "Authentication key", "Master key", "Last push counter", "Set keys" })
            {
                Assert.Contains(shown, html, StringComparison.Ordinal);
            }

            foreach (string absent in new[] { "Set password", "Clear password", "fixed for this kind of DCU", NoKeysNeeded, "Meter number", "Bytes sent" })
            {
                Assert.DoesNotContain(absent, html, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task Password_dialog_masks_and_never_prefills()
    {
        (_, Device dcu) = await DcuAsync();
        await ChangeAsync(dcu, profile => profile.SetPassword(new DevicePassword(OwnPassword)));

        await gateways.RunAsync(dcu.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetPasswordAsync");
            var dialog = (SetPasswordDialog)circuit.Opened!.Dialog!;

            Assert.Null(dialog.Password);
            Assert.Contains("type=\"password\"", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain(OwnPassword, circuit.Html(), StringComparison.Ordinal);

            // Nothing typed is refused under the field, and the stored password stays.
            await SaveAsync(dialog);
            Assert.Contains("Enter 1 to 32 characters: letters, digits, signs or spaces, in ASCII.", circuit.Html(), StringComparison.Ordinal);
            Assert.False(circuit.Opened.Result.IsCompleted, "a refusal keeps the dialog open");

            // The profile moves on while the dialog is open: what was typed is kept, and the second save goes through.
            await commands.SetKeysAsync(dcu.Profile, DeviceProfileCommandTests.KeyA, null, null);
            dialog.Password = "another";
            await SaveAsync(dialog);
            Assert.False(circuit.Opened.Result.IsCompleted, "a stale answer keeps the dialog open");
            Assert.Equal("another", dialog.Password);

            await SaveAsync(dialog);
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Contains("Password saved.", circuit.Notifications);
        });

        Assert.Equal(new DevicePassword("another"), (await commands.LoadAsync(dcu.Profile)).Password);
    }

    // MudBlazor's own handlers of the Escape key and of a click outside the dialog.
    [Theory]
    [InlineData("HandleEscapeAsync")]
    [InlineData("HandleBackgroundClickAsync")]
    public async Task Password_dialog_stays_open_while_it_sends(string dismissal)
    {
        (_, Device dcu) = await DcuAsync();

        await gateways.RunAsync(dcu.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetPasswordAsync");
            IDialogReference opened = circuit.Opened!;
            var dialog = (SetPasswordDialog)opened.Dialog!;

            // The panel is busy while its dialog is open, so it asks nothing else.
            await circuit.PressAsync("ClearPasswordAsync").WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Same(opened, circuit.Opened);

            circuit.Dispatcher.HoldNextCommand();
            Task sending = SaveAsync(dialog);
            await circuit.Dispatcher.Held;
            await GatewayConnectionPanelTests.DismissAsync(dialog, dismissal);

            Assert.False(opened.Result.IsCompleted, "the dialog stays open while it sends");
            Assert.True(GatewayConnectionPanelTests.CancelIsDisabled(circuit.Html()), "Cancel is disabled while the dialog sends");
            Assert.True(SaveAsync(dialog).IsCompleted, "a second Save sends nothing");

            circuit.Dispatcher.Release();
            await sending;

            // Refused, so nothing is being sent any more and the dialog can be dismissed again.
            Assert.False(opened.Result.IsCompleted, "a refusal keeps the dialog open");
            await GatewayConnectionPanelTests.DismissAsync(dialog, dismissal);
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });
    }

    [Fact]
    public async Task Password_dialog_of_the_model_sets_its_default()
    {
        (World world, Device dcu) = await DcuAsync();

        await gateways.RunAsync(
            world.GatewayModel.Value,
            async circuit =>
            {
                Task pressed = circuit.PressAsync("SetPasswordAsync");
                var dialog = (SetPasswordDialog)circuit.Opened!.Dialog!;
                Assert.Contains("type=\"password\"", circuit.Html(), StringComparison.Ordinal);

                // Another write moves the model's profile first.
                await SetModelPasswordAsync(world.GatewayModel);
                dialog.Password = "another";
                await SaveAsync(dialog);
                Assert.False(circuit.Opened.Result.IsCompleted, "a stale answer keeps the dialog open");

                await SaveAsync(dialog);
                await pressed.WaitAsync(TimeSpan.FromSeconds(30));
                Assert.Equal(["Password", "Set"], GatewayConnectionPanelTests.RowOf(circuit.Html(), "Password"));
            },
            typeof(DeviceModelConnectionPanel));

        Assert.Equal(new DevicePassword("another"), (await ModelProfileAsync(world.GatewayModel)).Password);
        Assert.Null((await commands.LoadAsync(dcu.Profile)).Password);
    }

    [Fact]
    public async Task Clear_password_asks_first_and_returns_each_to_none()
    {
        (World world, Device dcu) = await DcuAsync();
        await SetModelPasswordAsync(world.GatewayModel);
        await ChangeAsync(dcu, profile => profile.SetPassword(new DevicePassword(OwnPassword)));

        await gateways.RunAsync(dcu.Id, async circuit =>
        {
            await ClearAsync(circuit, "The device will use its model's password, or have none and stay Pending until a password is set.");
            Assert.Equal(["Password", "Set", "From model"], GatewayConnectionPanelTests.RowOf(circuit.Html(), "Password"));
        });

        await gateways.RunAsync(
            world.GatewayModel.Value,
            async circuit =>
            {
                await ClearAsync(circuit, "The model's devices that use this password will have none, and stay Pending until a password is set.");
                Assert.Equal(["Password", "Not set"], GatewayConnectionPanelTests.RowOf(circuit.Html(), "Password"));
            },
            typeof(DeviceModelConnectionPanel));

        Assert.Null((await commands.LoadAsync(dcu.Profile)).Password);
        Assert.Null((await ModelProfileAsync(world.GatewayModel)).Password);
    }

    [Fact]
    public async Task Reader_without_the_keys_right_sees_no_password_buttons()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(factory);
        (World world, Device dcu) = await DcuAsync(tree.North);
        await SetModelPasswordAsync(world.GatewayModel);
        await ChangeAsync(dcu, profile => profile.SetPassword(new DevicePassword(OwnPassword)));
        TestCaller deviceReader = await tree.CreateGrantedCallerAsync(
            tree.North, RbacScenario.Read, DeviceProfilePermissions.Read.Permission, DeviceProfilePermissions.Update.Permission);
        TestCaller modelReader = await tree.CreateGrantedCallerAsync(
            AuthorizationScope.RootId,
            ManufacturerPermissions.Read.Permission,
            DeviceModelProfilePermissions.Read.Permission,
            DeviceModelProfilePermissions.Update.Permission);

        string device = GatewayConnectionPanelTests.PanelOf(await gateways.GetDeviceAsync(dcu.Id, deviceReader));
        string model = await gateways.GetPageAsync(ModelPath(world, world.GatewayModel), modelReader);

        Assert.Equal(["Password", "Set", "Own"], GatewayConnectionPanelTests.RowOf(device, "Password"));
        Assert.Equal(["Password", "Set"], GatewayConnectionPanelTests.RowOf(model, "Password"));

        foreach (string html in new[] { device, model })
        {
            Assert.Contains("Edit connection", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Set password", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Clear password", html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Model_panel_shows_the_default_password_for_goldcard_only()
    {
        (World world, _) = await DcuAsync();
        await SetModelPasswordAsync(world.GatewayModel);

        string goldcard = await gateways.GetPageAsync(ModelPath(world, world.GatewayModel));
        string generic = await gateways.GetPageAsync(ModelPath(world, world.MeterModel));

        Assert.Equal(["Password", "Set"], GatewayConnectionPanelTests.RowOf(goldcard, "Password"));
        Assert.Contains("Set password", goldcard, StringComparison.Ordinal);
        Assert.Contains("Clear password", goldcard, StringComparison.Ordinal);
        Assert.Contains("1 of 1 devices inherit this password.", goldcard, StringComparison.Ordinal);
        Assert.DoesNotContain(ModelPassword, goldcard, StringComparison.Ordinal);

        foreach (string keys in new[] { "Default encryption key", "Default authentication key", "Default master key", "Set default keys", "devices inherit these keys" })
        {
            Assert.DoesNotContain(keys, goldcard, StringComparison.Ordinal);
            Assert.Contains(keys, generic, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Set password", generic, StringComparison.Ordinal);
        Assert.DoesNotContain("devices inherit this password", generic, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_dialog_of_a_dcu_asks_for_no_title_and_keeps_the_stored_one()
    {
        (_, Device dcu) = await DcuAsync();
        var title = new SystemTitle(RandomNumberGenerator.GetBytes(SystemTitle.Length));
        await ChangeAsync(dcu, profile => profile.EnterSystemTitle(title));
        string number = $"GCED{RandomNumberGenerator.GetInt32(10_000_000, 100_000_000)}";

        await gateways.RunAsync(dcu.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("EditAsync");
            var dialog = (EditDeviceConnectionDialog)circuit.Opened!.Dialog!;
            Assert.DoesNotContain("System title", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("The system title follows from the name", circuit.Html(), StringComparison.Ordinal);
            Assert.Contains("The DCU number: 1 to 16", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("Three letters, then 13 digits", circuit.Html(), StringComparison.Ordinal);

            typeof(EditDeviceConnectionDialog).GetField("name", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(dialog, number);
            await EventCallback.Factory.Create(dialog, dialog.SaveAsync).InvokeAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        DeviceProfile stored = await commands.LoadAsync(dcu.Profile);
        Assert.Equal(number, stored.LogicalDeviceName?.Value);
        Assert.Equal(title, stored.SystemTitle);
    }

    [Fact]
    public async Task Address_dialog_takes_a_meter_number_and_sends_its_ascii_bytes()
    {
        (World world, Device dcu) = await DcuAsync();
        Device meter = await gateways.MeterAsync(world, "meter", dcu);

        await gateways.RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            SetGatewayAddressDialog dialog = circuit.Dialog;
            Assert.Null(dialog.PhysicalAddress);
            Assert.Contains("Meter number", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("in hexadecimal", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("Bytes sent", circuit.Html(), StringComparison.Ordinal);

            Assert.False(ShowsError(circuit.Html(), NumberRefused), "the hint is no error");

            foreach (string refused in refusedNumbers)
            {
                dialog.PhysicalAddress = refused;
                await circuit.SaveAsync();

                Assert.True(ShowsError(circuit.Html(), NumberRefused), $"'{refused}' is refused under the field");
                Assert.Equal(refused, dialog.PhysicalAddress);
            }

            dialog.PhysicalAddress = $" {MeterNumber} ";
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            // The next dialog starts from the number, not from its bytes.
            pressed = circuit.PressAsync("SetAddressAsync");
            Assert.Equal(MeterNumber, circuit.Dialog.PhysicalAddress);
            Assert.Contains($"Bytes sent: {MeterNumberBytes}", circuit.Html(), StringComparison.Ordinal);
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        Assert.Equal(MeterNumberBytes, (await commands.LoadAsync(meter.Profile)).GatewayPhysicalAddress?.ToString());
        Assert.Equal(
            [meter.IdText, "0", $"{MeterNumber}Bytes sent: {MeterNumberBytes}"],
            GatewayConnectionPanelTests.RowOf(GatewayConnectionPanelTests.AddressListOf(await PanelAsync(dcu)), meter.IdText)[..3]);
    }

    // The meter was registered, with an address, before its DCU's model followed the standard.
    [Fact]
    public async Task Address_dialog_opens_on_a_binary_address()
    {
        (World world, Device dcu) = await DcuAsync();
        Device meter = await gateways.MeterAsync(world, "meter", dcu);
        await gateways.SetAddressAsync(meter, 5, BinaryAddress);

        Assert.Equal($"Bytes sent: {BinaryAddress}", GatewayConnectionPanelTests.RowOf(await PanelAsync(meter), "Meter number")[1]);

        await gateways.RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            SetGatewayAddressDialog dialog = circuit.Dialog;
            string dialogHtml = circuit.Html()[circuit.Html().IndexOf("mud-dialog", StringComparison.Ordinal)..];

            Assert.Null(dialog.PhysicalAddress);
            Assert.Equal("5", dialog.NetworkId);
            Assert.Contains($"Bytes sent: {BinaryAddress}", dialogHtml, StringComparison.Ordinal);

            dialog.PhysicalAddress = MeterNumber;
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        DeviceProfile stored = await commands.LoadAsync(meter.Profile);
        Assert.Equal(MeterNumberBytes, stored.GatewayPhysicalAddress?.ToString());
        Assert.Equal(new GatewayNetworkId(5), stored.GatewayNetworkId);
    }

    // The same digits are an address in hex and a meter number, and stand for different bytes.
    [Theory]
    [InlineData("goldcard-dcu", "generic")]
    [InlineData("generic", "goldcard-dcu")]
    public async Task Address_dialog_does_not_save_when_its_gateway_takes_the_other_form_meanwhile(string before, string after)
    {
        World world = await gateways.WorldAsync();
        await FollowAsync(world.GatewayModel, new DeviceStandardCode(before));
        Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await gateways.MeterAsync(world, "meter", gateway);

        await gateways.RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            circuit.Dialog.PhysicalAddress = MeterNumber;
            await FollowAsync(world.GatewayModel, new DeviceStandardCode(after));
            await commands.SetKeysAsync(meter.Profile, DeviceProfileCommandTests.KeyA, null, null);

            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Contains("The meter's gateway/DCU changed meanwhile, so the address was not saved.", circuit.Notifications);
        });

        Assert.Null((await commands.LoadAsync(meter.Profile)).GatewayPhysicalAddress);
    }

    [Fact]
    public async Task Address_dialog_of_other_gateways_still_takes_hex()
    {
        World world = await gateways.WorldAsync();
        Device gateway = await gateways.DeviceAsync(world, "gateway", world.GatewayModel);
        Device meter = await gateways.MeterAsync(world, "meter", gateway);

        await gateways.RunAsync(meter.Id, async circuit =>
        {
            Task pressed = circuit.PressAsync("SetAddressAsync");
            Assert.Contains("1 to 32 bytes in hexadecimal, such as 0A 0B 0C 01.", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("Meter number", circuit.Html(), StringComparison.Ordinal);
            Assert.DoesNotContain("Bytes sent", circuit.Html(), StringComparison.Ordinal);

            circuit.Dialog.PhysicalAddress = MeterNumber;
            await circuit.SaveAsync();
            await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        });

        Assert.Equal(MeterNumber, (await commands.LoadAsync(meter.Profile)).GatewayPhysicalAddress?.ToString());
    }

    [Theory]
    [InlineData(MeterNumber, MeterNumberBytes)]
    [InlineData("A-1 b", "412D312062")]
    public void Meter_number_and_its_bytes_name_each_other(string number, string hex)
    {
        Assert.Equal(hex, MeterNumberText.ToHex(number));
        Assert.Equal(number, MeterNumberText.FromHex(hex));
        Assert.Equal(Convert.ToHexString(Encoding.ASCII.GetBytes(number)), hex);
    }

    // Shown as a number, the last would lose its space when it is saved again.
    [Theory]
    [InlineData(BinaryAddress)]
    [InlineData("31320D")]
    [InlineData("313220")]
    [InlineData(null)]
    public void Address_that_is_no_meter_number_has_no_text(string? hex) => Assert.Null(MeterNumberText.FromHex(hex));

    private static string ModelPath(World world, DeviceModelInternalId model) =>
        $"/dm/manufacturers/{world.Manufacturer.Value}/models/{model.Value}";

    // The hint reads the same as the error, so the field's error mark tells them apart.
    private static bool ShowsError(string html, string text) =>
        html.Contains("mud-input-error", StringComparison.Ordinal) && html.Contains(text, StringComparison.Ordinal);

    private static Task SaveAsync(SetPasswordDialog dialog) => EventCallback.Factory.Create(dialog, dialog.SaveAsync).InvokeAsync();

    // Presses the panel's Clear password, reads the question and answers yes.
    private static async Task ClearAsync(GatewayConnectionPanelTests.Circuit circuit, string question)
    {
        Task pressed = circuit.PressAsync("ClearPasswordAsync");
        Assert.Contains(question, circuit.Html(), StringComparison.Ordinal);
        circuit.Opened!.Close(DialogResult.Ok(true));
        await pressed.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Contains("Password cleared.", circuit.Notifications);
    }

    /// <summary>A gateway whose model follows the Goldcard standard, with no password.</summary>
    private async Task<(World World, Device Dcu)> DcuAsync(Guid? scopeId = null)
    {
        World world = await gateways.WorldAsync();
        await FollowAsync(world.GatewayModel, GoldcardDcuStandard.StandardCode);

        return (world, await gateways.DeviceAsync(world, "dcu", world.GatewayModel, scopeId));
    }

    private Task FollowAsync(DeviceModelInternalId model, DeviceStandardCode standard) =>
        SendToModelAsync(model, id => new UpdateDeviceModelProfileCommand(id, standard, null));

    private Task SetModelPasswordAsync(DeviceModelInternalId model) =>
        SendToModelAsync(model, id => new SetDefaultPasswordCommand(id, ModelPassword));

    private async Task SendToModelAsync<TResponse>(DeviceModelInternalId model, Func<DeviceModelProfileId, IRequest<ErrorOr<TResponse>>> command)
    {
        var id = new DeviceModelProfileId(await DeviceModelProfileCommandTests.WaitForModelProfileAsync(factory, model.Value));
        using IServiceScope scope = factory.Services.CreateScope();
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();
        ErrorOr<Versioned<DeviceModelProfileQueryResponse>> loaded =
            await dispatcher.SendVersionedAsync(new GetDeviceModelProfileByIdQueryCommand(id));
        Assert.False(loaded.IsError);
        ErrorOr<Versioned<TResponse>> sent = await dispatcher.SendVersionedAsync(command(id), loaded.Value.Version);
        Assert.False(sent.IsError, sent.IsError ? $"{sent.FirstError.Code}: {sent.FirstError.Description}" : string.Empty);
    }

    private async Task<DeviceModelProfile> ModelProfileAsync(DeviceModelInternalId model)
    {
        using IServiceScope scope = factory.Services.CreateScope();

        return (await scope.ServiceProvider.GetRequiredService<IDeviceModelProfileRepository>()
            .GetByModelAsync(new DeviceModelReference(model.Value)))!;
    }

    private async Task ChangeAsync(Device device, Action<DeviceProfile> change)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        change((await scope.ServiceProvider.GetRequiredService<IDeviceProfileRepository>().GetAsync(new DeviceProfileId(device.Profile)))!);
        await scope.ServiceProvider.GetRequiredService<IDeviceCommunicationUnitOfWork>().SaveChangesAsync();
    }

    private async Task<string> PanelAsync(Device device) => GatewayConnectionPanelTests.PanelOf(await gateways.GetDeviceAsync(device.Id));
}
