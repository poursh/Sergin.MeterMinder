using Sergin.Administration.Notifications;
using Sergin.Administration.Settings;
using Sergin.Administration.UserAccess;
using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceManagement;
using Sergin.MeterMinder.Hosts.All.Components;
using Sergin.MeterMinder.Hosts.All.Theming;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Infrastructure.Tasks.TickerQ;
using Sergin.SharedKernel.Modules;
using Sergin.SharedKernel.Presentation.Blazor.Theming;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("sergin-all");

IReadOnlyCollection<ISerginModule> modules = [new DeviceManagementModule(), new UserAccessModule(), new SettingsModule(), new NotificationsModule(), new DeviceCommunicationModule()];

builder.AddSerginBlazorApp(modules, configureHome: home => home.UseComponent<MeterMinderHome>());

// The Meter Minder design system: palette, type and layout sizes for the shell and every module page.
builder.Services.Configure<SerginThemeOptions>(MeterMinderTheme.Configure);

// The host's own texts (its home slot's product copy), beside the modules' and SharedKernel's in the catalog.
builder.Services.AddSingleton(TextSource.FromTypes("MeterMinder", TextOrigin.Ui, typeof(MeterMinderTexts)));

// The scheduling engine: a blank Sergin:Tasks:TickerQ:LicensePath runs the in-process stand-in (run now works,
// saved schedules never fire); a set path runs real TickerQ.
builder.Services.AddSerginTickerQ(builder.Configuration.GetSection("Sergin"), builder.Configuration["Sergin:ConnectionStrings:Database"] ?? string.Empty);

WebApplication app = builder.Build();

app.UseSerginTickerQ();

await app.UseSerginWebUiAsync<App>(modules);

// Development only, and only with a licence: TickerQ's tables, created once after the migrations have created the database.
await app.EnsureSerginTickerQStoreAsync();

await app.RunAsync();

public partial class Program;
