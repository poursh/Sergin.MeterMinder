using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Localization;
using Sergin.SharedKernel.Application.Localizations;
using ErrorOr;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Application.Tasks.Commands;
using Sergin.SharedKernel.Application.Tasks.Queries;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Tasks;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Tasks;
using Sergin.Administration.UserAccess.Domain.Scopes;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;

using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views.Parts;
using Sergin.SharedKernel.Presentation.Blazor.Tasks.Runs;
using Sergin.SharedKernel.Presentation.Localizations;

namespace Sergin.MeterMinder.IntegrationTests.All.Tasks;

/// <summary>
/// The task schedule UI parts as the prerender draws them on the test-only <c>/tst/probes/{id}</c> page: the section
/// of a record's schedules (hidden without the manage permission), the Schedule action (hidden without the command's
/// permission), the cron picker's pure parts, and the pseudo-locale check of the page — the sweep itself drives the
/// real host, which carries no probe page, so this covers the new parts under the same rule.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed partial class TaskUiTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private const string TouchName = "tst.probes.touch";
    private const string PseudoCulture = "qps-Ploc";
    private const string Cron = "15 3 * * *";
    private const string EngineOff = "Scheduled runs are off until the scheduling engine is configured. Run now still works.";

    private readonly TestTranslationStore translations = new();

    private WebApplicationFactory<Program> host = default!;
    private ProbeUserContextFactory users = default!;
    private RbacScenario tree = default!;

    public async Task InitializeAsync()
    {
        translations.AddLanguage(PseudoCulture, published: true);

        host = TaskTestHost.Create(factory, builder =>
        {
            builder.ConfigureServices(services =>
            {
                ProbeHandlers.AddTo(services);
                ScheduleProbeUiModule.AddTo(services);
                ProbeUserContextFactory.AddTo(services);
                services.Replace(ServiceDescriptor.Scoped<IUiTimeZoneStore, FixedTimeZoneStore>());
            });

            builder.ConfigureTestServices(services => services.AddSingleton<ITranslationStore>(translations));
        });

        users = host.Services.GetRequiredService<ProbeUserContextFactory>();
        await TaskTestHost.ResetSchemaAsync(host);
        tree = await RbacScenario.BuildAsync(host);
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Section_CommandFilter_WithLabel_NamesTheCommandByItsLabel()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        string filtered = await GetAsync($"/tst/probes/{probe}?schedules={TouchName}&label=true");

        Assert.Contains($"Showing {ScheduleProbeUiTexts.CommandTitle.Default}", filtered, StringComparison.Ordinal);
        Assert.DoesNotContain($"Showing {TouchName}", filtered, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Section_CommandFilter_ShowsOnlyThatCommand_AndClears()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await CreateTaskAsync(probe);
        await CreateTaskAsync(probe, "tst.probes.touch-one");
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        string filtered = await GetAsync($"/tst/probes/{probe}?schedules={TouchName}");

        Assert.Contains($"Showing {TouchName}", filtered, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(filtered, "<span>" + Regex.Escape(TouchName) + "</span>"));
        Assert.DoesNotContain("tst.probes.touch-one", filtered, StringComparison.Ordinal);

        string all = await GetAsync($"/tst/probes/{probe}");

        Assert.DoesNotContain("Showing", all, StringComparison.Ordinal);
        Assert.Contains("tst.probes.touch-one", all, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(all, "<span>" + Regex.Escape(TouchName) + "</span>"));
    }

    [Fact]
    public async Task Section_CountOf_CountsTaskSchedulesPerCommand()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await CreateTaskAsync(probe);
        await CreateTaskAsync(probe, "tst.probes.touch-one");
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        // Counted from the full load, so a filter on the display does not change it.
        Assert.Contains("data-count=\"2\"", await GetAsync($"/tst/probes/{probe}"), StringComparison.Ordinal);
        Assert.Contains("data-count=\"2\"", await GetAsync($"/tst/probes/{probe}?schedules=tst.probes.touch-one"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Section_Prerenders_TasksForTheRecord()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        string html = await GetAsync($"/tst/probes/{probe}");

        Assert.Contains("Scheduled tasks", html, StringComparison.Ordinal);
        Assert.Contains(Cron, html, StringComparison.Ordinal);
        Assert.Contains(TouchName, html, StringComparison.Ordinal);
        Assert.Contains("Schedule…", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Section_Hidden_WithoutManage()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await GrantAsync(ScheduleProbePermissions.Touch);

        string html = await GetAsync($"/tst/probes/{probe}");

        Assert.DoesNotContain("Scheduled tasks", html, StringComparison.Ordinal);
        Assert.DoesNotContain(Cron, html, StringComparison.Ordinal);
        Assert.DoesNotContain("Schedule…", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScheduleAction_Hidden_WithoutCommandPermission()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage);

        string html = await GetAsync($"/tst/probes/{probe}");

        // The section is there (Manage is held); the action is not (the command's own permission is not).
        Assert.Contains("Scheduled tasks", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Schedule…", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Page_UnderPseudoLocale_HasNoLiteralText()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        await ApplyPseudoLocaleAsync();

        string html = await GetAsync($"/tst/probes/{probe}", PseudoCulture);

        // From the page's own body on: the app bar and drawer are the shell's, swept with the real host.
        int marker = html.IndexOf("sergin-aggregate-page", StringComparison.Ordinal);
        Assert.True(marker > 0, "The probe page rendered no view body.");

        int start = html.IndexOf('>', marker) + 1;

        // The task's own values — its command name, cron and zone — are data; so is the next run, a culture-formatted date.
        string[] data = [probe.ToString(), TouchName, Cron, "UTC"];
        string[] leftovers =
        [
            .. PseudoLocaleSweepTests.VisibleTexts("<body>" + html[start..])
                .Where(text => !PseudoLocaleSweepTests.IsTranslatedOrData(text, data) && !FormattedDate().IsMatch(text)),
        ];

        Assert.True(leftovers.Length == 0, "Untranslated text:\n" + string.Join('\n', leftovers));
        Assert.Contains("⟦Scheduled tasks⟧", WebUtility.HtmlDecode(html), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScheduleDialog_RendersItsParts_UnderPseudoLocale()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        await ApplyPseudoLocaleAsync();

        CultureInfo previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(PseudoCulture);

        try
        {
            await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
            IDialogService dialogs = scope.ServiceProvider.GetRequiredService<IDialogService>();

            // Outside a request nothing has told the navigation manager where it is; the dialog provider listens to it.
            ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
                .Initialize("http://localhost/", $"http://localhost/tst/probes/{probe}");

            await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
            string html = await renderer.Dispatcher.InvokeAsync(async () =>
            {
                HtmlRootComponent root = await renderer.RenderComponentAsync<ProbeDialogProviders>();
                DialogParameters<SerginScheduleDialog> parameters = new()
                {
                    { dialog => dialog.Schema, TasksDbContext.Schema },
                    { dialog => dialog.CommandTitle, ScheduleProbeUiTexts.CommandTitle },
                    { dialog => dialog.BuildTemplate, () => new TouchProbeCommand(new ScheduleProbeId(probe), new ProbeNote("note")) },
                    { dialog => dialog.Targets, new[] { new TaskScheduleTarget(probe) } },
                    { dialog => dialog.TargetLabels, new[] { probe.ToString() } },
                };

                await dialogs.ShowAsync<SerginScheduleDialog>(string.Empty, parameters);

                // The dialog renders after the provider is told; wait for it, not for a fixed time.
                for (int attempt = 0; attempt < 50 && !root.ToHtmlString().Contains("⟦Run now⟧", StringComparison.Ordinal); attempt++)
                {
                    await Task.Delay(100);
                }

                return WebUtility.HtmlDecode(root.ToHtmlString());
            });

            foreach (string expected in new[] { "⟦Touch the probe⟧", "⟦Run now⟧", "⟦Save⟧", "⟦Records⟧", "⟦Schedule⟧", "⟦Next runs⟧", "⟦Time zone: " })
            {
                Assert.Contains(expected, html, StringComparison.Ordinal);
            }

            string[] data = [probe.ToString(), TimeZoneInfo.Utc.DisplayName, "02:00"];
            string[] leftovers =
            [
                .. PseudoLocaleSweepTests.VisibleTexts("<body>" + html + "</body>")
                    .Where(text => !PseudoLocaleSweepTests.IsTranslatedOrData(text, data) && !FormattedDate().IsMatch(text)),
            ];

            Assert.True(leftovers.Length == 0, "Untranslated text:" + Environment.NewLine + string.Join(Environment.NewLine, leftovers));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [Fact]
    public void CronPicker_DailyAt0200_Produces_0_2_Star() =>
        Assert.Equal("0 2 * * *", SerginCronPicker.ToCron(CronChoice.Daily, new TimeOnly(2, 0)));

    [Fact]
    public void CronPicker_BuildsHourlyAndWeekly()
    {
        Assert.Equal("30 * * * *", SerginCronPicker.ToCron(CronChoice.Hourly, new TimeOnly(9, 30)));
        Assert.Equal("5 14 * * 3", SerginCronPicker.ToCron(CronChoice.Weekly, new TimeOnly(14, 5), DayOfWeek.Wednesday));
        Assert.Equal("*/10 * * * *", SerginCronPicker.ToCron(CronChoice.Custom, new TimeOnly(0, 0), custom: "*/10 * * * *"));
    }

    [Theory]
    [InlineData("0 2 * * *", CronChoice.Daily)]
    [InlineData("30 * * * *", CronChoice.Hourly)]
    [InlineData("5 14 * * 3", CronChoice.Weekly)]
    [InlineData("0 0 1 * *", CronChoice.Custom)]
    [InlineData("0 0 0 * * *", CronChoice.Custom)]
    public void CronPicker_ReadsBackTheChoiceItBuilds(string cron, CronChoice expected) =>
        Assert.Equal(expected, SerginCronPicker.ChoiceOf(cron));

    [Fact]
    public async Task Section_ShowsTheEnginesNextRun_OrNotAvailable()
    {
        Guid probe = await CreateProbeAsync();
        await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        // The fake engine's next run is 02:00 UTC the next day.
        string withRun = await GetAsync($"/tst/probes/{probe}");
        Assert.Matches(@"\d{1,2} \p{L}+ \d{4} 02:00", withRun);
        Assert.DoesNotContain("Not available", withRun, StringComparison.Ordinal);

        host.Services.GetRequiredService<FakeTaskEngine>().NoOccurrences = true;
        string without = await GetAsync($"/tst/probes/{probe}");
        Assert.Contains("Not available", without, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScheduleDialog_OnAStaleSave_ReloadsTheVersion_AndKeepsTheDialogOpen()
    {
        Guid probe = await CreateProbeAsync();
        TaskScheduleId id = await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        IDialogService dialogs = scope.ServiceProvider.GetRequiredService<IDialogService>();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/tst/probes/{probe}");

        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            await renderer.RenderComponentAsync<ProbeDialogProviders>();
            DialogParameters<SerginScheduleDialog> parameters = new()
            {
                { dialog => dialog.Schema, TasksDbContext.Schema },
                { dialog => dialog.CommandTitle, ScheduleProbeUiTexts.CommandTitle },
                { dialog => dialog.BuildTemplate, () => new TouchProbeCommand(new ScheduleProbeId(probe), new ProbeNote("note")) },
                { dialog => dialog.Targets, new[] { new TaskScheduleTarget(probe) } },
                { dialog => dialog.TargetLabels, new[] { probe.ToString() } },
                { dialog => dialog.EditingId, id },
            };

            IDialogReference reference = await dialogs.ShowAsync<SerginScheduleDialog>(string.Empty, parameters);
            var dialog = (SerginScheduleDialog)reference.Dialog!;

            for (int attempt = 0; attempt < 50 && dialog.Version is null; attempt++)
            {
                await Task.Delay(100);
            }

            RowVersion opened = dialog.Version!.Value;

            // Someone else saves the schedule: its version moves on.
            ErrorOr<Versioned<UpdateTaskScheduleCommandResponse>> elsewhere = await UpdateCronAsync(id, "30 4 * * *");
            Assert.False(elsewhere.IsError, elsewhere.IsError ? elsewhere.FirstError.Description : string.Empty);

            // The dialog's save is now stale: it reads the task again instead of keeping its old version.
            await dialog.SaveAsync();

            Assert.NotEqual(opened, dialog.Version);
            Assert.Equal(elsewhere.Value.Version, dialog.Version);
        });
    }

    [Fact]
    public async Task EngineOn_HidesTheOffLine()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);

        string html = await GetAsync($"/tst/probes/{probe}");

        Assert.Contains("Scheduled tasks", html, StringComparison.Ordinal);
        Assert.DoesNotContain(EngineOff, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EngineOff_SectionShowsTheOffLine()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        host.Services.GetRequiredService<FakeTaskEngine>().FiresTriggers = false;

        string html = await GetAsync($"/tst/probes/{probe}");

        Assert.Contains(EngineOff, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ScheduleDialog_ShowsTheOffLine_OnlyWhenTheEngineFiresNothing(bool firesTriggers, bool expected)
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        host.Services.GetRequiredService<FakeTaskEngine>().FiresTriggers = firesTriggers;

        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        IDialogService dialogs = scope.ServiceProvider.GetRequiredService<IDialogService>();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/tst/probes/{probe}");

        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<ProbeDialogProviders>();
            DialogParameters<SerginScheduleDialog> parameters = new()
            {
                { dialog => dialog.Schema, TasksDbContext.Schema },
                { dialog => dialog.CommandTitle, ScheduleProbeUiTexts.CommandTitle },
                { dialog => dialog.BuildTemplate, () => new TouchProbeCommand(new ScheduleProbeId(probe), new ProbeNote("note")) },
                { dialog => dialog.Targets, new[] { new TaskScheduleTarget(probe) } },
                { dialog => dialog.TargetLabels, new[] { probe.ToString() } },
            };

            await dialogs.ShowAsync<SerginScheduleDialog>(string.Empty, parameters);

            for (int attempt = 0; attempt < 50 && !root.ToHtmlString().Contains("Run now", StringComparison.Ordinal); attempt++)
            {
                await Task.Delay(100);
            }

            return WebUtility.HtmlDecode(root.ToHtmlString());
        });

        Assert.Contains("Run now", html, StringComparison.Ordinal);
        Assert.Equal(expected, html.Contains(EngineOff, StringComparison.Ordinal));
    }

    [Fact]
    public async Task OneOffRuns_RunningRow_HasCancelAndProgress_AndCancelling_Reloads()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        Guid run = await RunOnceAsync(probe);

        await using AsyncServiceScope scope = OpenScope(probe);
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SectionHost.Section = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<SectionHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(SectionHost.TargetId)] = probe }));
            string Html() => WebUtility.HtmlDecode(root.ToHtmlString());

            Assert.Matches(RecentRunCancelButton(), Html());
            Assert.Contains("sergin-run-progress", Html(), StringComparison.Ordinal);

            await SectionHost.Section!.CancelRunAsync(run);

            string html = Html();
            Assert.DoesNotMatch(RecentRunCancelButton(), html);
            Assert.DoesNotContain("sergin-run-progress", html, StringComparison.Ordinal);
            // The Task runs page's status cell: the outcome chip, then the counts under it.
            Assert.Matches(@"sergin-run-status[^>]*>[\s\S]{0,300}?>Cancelled</span>[\s\S]{0,100}?<span[^>]*>0 of 1 succeeded, 0 failed, 1 cancelled</span>", html);
        });
    }

    [Fact]
    public async Task SchedulesSection_NotCancelableOneOffRun_HasNoCancel()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        await using (AsyncServiceScope starter = host.Services.CreateAsyncScope())
        {
            starter.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
            ErrorOr<TaskScheduleRunStartedResponse> started = await starter.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(
                new RunTaskOnceCommand(
                    TasksDbContext.Schema,
                    new FixedProbeCommand(new ScheduleProbeId(probe), "fixed"),
                    [new TaskScheduleTarget(probe)]));
            Assert.False(started.IsError, started.IsError ? started.FirstError.Description : string.Empty);
        }

        await using AsyncServiceScope scope = OpenScope(probe);
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SectionHost.Section = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<SectionHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(SectionHost.TargetId)] = probe }));
            string html = WebUtility.HtmlDecode(root.ToHtmlString());

            Assert.Contains("sergin-run-progress", html, StringComparison.Ordinal);
            Assert.DoesNotMatch(RecentRunCancelButton(), html);
            Assert.Contains("Can't be cancelled", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task OneOffRuns_NameWhatStartedEachRun()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        await using (AsyncServiceScope starter = host.Services.CreateAsyncScope())
        {
            starter.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
            ISerginDispatcher dispatcher = starter.ServiceProvider.GetRequiredService<ISerginDispatcher>();

            ErrorOr<TaskScheduleRunStartedResponse> once = await dispatcher.SendAsync(
                new RunTaskOnceCommand(TasksDbContext.Schema, new FixedProbeCommand(new ScheduleProbeId(probe), "fixed"), [new TaskScheduleTarget(probe)]));
            Assert.False(once.IsError, once.IsError ? once.FirstError.Description : string.Empty);

            ErrorOr<TaskRunStartedResponse> manual = await dispatcher.StartTaskAsync(new FixedProbeCommand(new(Guid.Empty), "fixed"), [new TaskTarget(probe)]);
            Assert.False(manual.IsError, manual.IsError ? manual.FirstError.Description : string.Empty);
        }

        await using AsyncServiceScope scope = OpenScope(probe);
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SectionHost.Section = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<SectionHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(SectionHost.TargetId)] = probe }));
            string html = WebUtility.HtmlDecode(root.ToHtmlString());
            string table = html[html.IndexOf("sergin-recent-runs", StringComparison.Ordinal)..];

            Assert.Contains("<th>Trigger</th>", table, StringComparison.Ordinal);
            Assert.Contains("<td>One-off</td>", table, StringComparison.Ordinal);
            Assert.Contains("<td>Manual</td>", table, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task OneOffRuns_CancellingARunThatFinished_ReloadsSilently()
    {
        Guid probe = await CreateProbeAsync();
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        Guid run = await RunOnceAsync(probe);

        await using AsyncServiceScope scope = OpenScope(probe);
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SectionHost.Section = null;
            HtmlRootComponent root = await renderer.RenderComponentAsync<SectionHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(SectionHost.TargetId)] = probe }));
            ISnackbar snackbar = scope.ServiceProvider.GetRequiredService<ISnackbar>();

            // Finished behind the section's back: its Cancel is still shown, and the answer is RunFinished.
            await CompleteRunAsync(run);
            await SectionHost.Section!.CancelRunAsync(run);

            Assert.Empty(snackbar.ShownSnackbars);
            string html = WebUtility.HtmlDecode(root.ToHtmlString());
            Assert.DoesNotMatch(RecentRunCancelButton(), html);
            Assert.Contains("1 of 1 succeeded, 0 failed", html, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task RunsDialog_ShowsCancelledAndProgress()
    {
        Guid probe = await CreateProbeAsync();
        Guid other = await CreateProbeAsync();
        TaskScheduleId task = await CreateTaskAsync(probe);
        await GrantAsync(TaskPermissions.Manage, ScheduleProbePermissions.Touch);
        Guid run = await SeedTaskRunAsync(task, cancelled: probe, running: other, progress: 40);

        await using AsyncServiceScope scope = OpenScope(probe);
        IDialogService dialogs = scope.ServiceProvider.GetRequiredService<IDialogService>();
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            HtmlRootComponent root = await renderer.RenderComponentAsync<ProbeDialogProviders>();
            DialogParameters<SerginTaskRunsDialog> parameters = new()
            {
                { dialog => dialog.Schema, TasksDbContext.Schema },
                { dialog => dialog.ScheduleId, task },
                { dialog => dialog.CommandName, TouchName },
            };

            IDialogReference reference = await dialogs.ShowAsync<SerginTaskRunsDialog>(string.Empty, parameters);

            for (int attempt = 0; attempt < 50 && !root.ToHtmlString().Contains("sergin-runs", StringComparison.Ordinal); attempt++)
            {
                await Task.Delay(100);
            }

            await ((SerginTaskRunsDialog)reference.Dialog!).ShowItemsAsync(run);

            return WebUtility.HtmlDecode(root.ToHtmlString());
        });

        string items = html[html.IndexOf("sergin-run-items", StringComparison.Ordinal)..];
        Assert.Matches($@"<td>{probe}</td>\s*<td>Cancelled</td>", items);
        Assert.Matches($@"<td>{other}</td>\s*<td>Running · 40%</td>", items);
        Assert.DoesNotContain("Failed", items, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0, "2 of 3 succeeded, 1 failed")]
    [InlineData(1, 0, "2 of 3 succeeded, 1 failed, 1 cancelled")]
    [InlineData(0, 4, "2 of 3 succeeded, 1 failed, 4 skipped")]
    [InlineData(1, 4, "2 of 3 succeeded, 1 failed, 1 cancelled, 4 skipped")]
    public async Task RunSummary_CountsCancelledAndSkippedRecords(int cancelled, int skipped, string expected)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        string summary = TaskRunRows.Summary(
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>(),
            scope.ServiceProvider.GetRequiredService<ICultureFormatter>(),
            succeeded: 2,
            total: 3,
            failed: 1,
            cancelled,
            skipped);

        Assert.Equal(expected, summary);
    }

    [Fact]
    public async Task SkippedItem_ShowsItsStatus()
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        var item = new TaskRunItemListItem(
            Guid.CreateVersion7(), TaskRunItemStatus.Skipped, 0, "Tasks.AlreadyRunningOnRecord", "Skipped.", DateTime.UtcNow, null);

        string status = TaskUiFormat.ItemStatus(
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>(),
            scope.ServiceProvider.GetRequiredService<ICultureFormatter>(),
            item);

        Assert.Equal("Skipped", status);
    }

    [Theory]
    [InlineData(3, 1, "Started for 2 records. 1 skipped: already running.")]
    [InlineData(3, 0, "Started for 3 records. It keeps running in the background.")]
    public async Task StartedSnackbar_CountsSkippedRecords(int targets, int skipped, string expected)
    {
        await using AsyncServiceScope scope = OpenScope(Guid.CreateVersion7());
        ISnackbar snackbar = scope.ServiceProvider.GetRequiredService<ISnackbar>();

        GeneratedTaskStarts.Notify(
            scope.ServiceProvider.GetRequiredService<ActivityPanelState>(),
            snackbar,
            scope.ServiceProvider.GetRequiredService<IStringLocalizer>(),
            scope.ServiceProvider.GetRequiredService<ICultureFormatter>(),
            targets,
            skipped);

        Assert.Equal(expected, Assert.Single(snackbar.ShownSnackbars).Message);
    }

    [GeneratedRegex(@"sergin-recent-run-cancel", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RecentRunCancelButton();

    private AsyncServiceScope OpenScope(Guid probe)
    {
        AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/tst/probes/{probe}");

        return scope;
    }

    // A one-off run as the dialog's Run now starts it: the fake engine runs nothing, so it stays Running.
    private async Task<Guid> RunOnceAsync(Guid probe)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;

        ErrorOr<TaskScheduleRunStartedResponse> result = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>().SendAsync(
            new RunTaskOnceCommand(
                TasksDbContext.Schema,
                new TouchProbeCommand(new ScheduleProbeId(probe), new ProbeNote("note")),
                [new TaskScheduleTarget(probe)]));
        Assert.False(result.IsError, result.IsError ? result.FirstError.Description : string.Empty);

        return result.Value.RunId;
    }

    private async Task CompleteRunAsync(Guid runId)
    {
        using IServiceScope scope = host.Services.CreateScope();
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();

        // The run and its one item finish together, as a real completion leaves them: an unfinished item would still read Running.
        DateTime now = DateTime.UtcNow;
        TaskRun run = await context.TaskRuns.FindAsync(runId) ?? throw new InvalidOperationException("run missing");
        foreach (TaskRunItem item in await context.TaskRunItems.Where(item => item.RunId == runId).ToListAsync())
        {
            item.MarkSucceeded(now);
        }

        run.Complete(1, 0, 0, now);
        await context.SaveChangesAsync();
    }

    // A run of the schedule with one item cancelled and one still running at the given percent.
    private async Task<Guid> SeedTaskRunAsync(TaskScheduleId task, Guid cancelled, Guid running, int progress)
    {
        using IServiceScope scope = host.Services.CreateScope();
        string path = (await scope.ServiceProvider.GetRequiredService<IScopePathResolver>().GetPathAsync(Scope.RootId.Value))!;
        DateTime now = DateTime.UtcNow;

        var run = TaskRun.Start(
            new TaskRunDefinition(task, TaskRunTrigger.Schedule, users.Current!.Id, Scope.RootId.Value, path, TouchName, "{}"), 2, now);
        var stopped = TaskRunItem.Create(run.Id, cancelled, now);
        stopped.MarkCancelled(now);
        var going = TaskRunItem.Create(run.Id, running, now);
        going.MarkRunning(now);
        going.SetProgress(progress);

        ITaskStore store = scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema);
        store.AddRun(run, [stopped, going]);
        await store.SaveAsync(CancellationToken.None);

        return run.Id;
    }

    /// <summary>The providers the section's tooltips render into, and a handle on the section.</summary>
    private sealed class SectionHost : ComponentBase
    {
        public static SerginTaskSchedulesSection? Section { get; set; }

        [Parameter]
        public Guid TargetId { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<SerginTaskSchedulesSection>(1);
            builder.AddComponentParameter(2, nameof(SerginTaskSchedulesSection.Schema), TasksDbContext.Schema);
            builder.AddComponentParameter(3, nameof(SerginTaskSchedulesSection.TargetId), TargetId);
            builder.AddComponentParameter(4, nameof(SerginTaskSchedulesSection.PollInterval), TimeSpan.FromHours(1));
            builder.AddComponentReferenceCapture(5, instance => Section = (SerginTaskSchedulesSection)instance);
            builder.CloseComponent();
        }
    }

    [GeneratedRegex(@"^\d{1,2} \p{L}+ \d{4} \d{2}:\d{2}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FormattedDate();

    private async Task ApplyPseudoLocaleAsync()
    {
        foreach (TextCatalogEntry entry in host.Services.GetRequiredService<TextCatalog>().Entries)
        {
            translations.Set(PseudoCulture, entry.Definition.Key.Value, $"⟦{entry.Definition.Default}⟧", entry.Definition.Default);
        }

        // A request loads its culture into the cache; the in-process render has none, so it is loaded here.
        await host.Services.GetRequiredService<ITranslationCache>().EnsureLoadedAsync(PseudoCulture, CancellationToken.None);
    }

    private async Task<Guid> CreateProbeAsync()
    {
        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(Scope.RootId.Value);
        TasksDbContext context = scope.ServiceProvider.GetRequiredService<TasksDbContext>();

        var probe = ScheduleProbe.Create();
        context.Probes.Add(probe);
        await context.SaveChangesAsync();

        return probe.Id.Value;
    }

    private async Task<ErrorOr<Versioned<UpdateTaskScheduleCommandResponse>>> UpdateCronAsync(TaskScheduleId id, string cron)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = users.Current!;
        ISerginDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<ISerginDispatcher>();

        ErrorOr<Versioned<TaskScheduleResponse>> current =
            await dispatcher.SendVersionedAsync(new GetTaskScheduleByIdQuery(TasksDbContext.Schema, id));

        return await dispatcher.SendVersionedAsync(
            new UpdateTaskScheduleCommand(
                TasksDbContext.Schema,
                id,
                new TouchProbeCommand(new ScheduleProbeId(Guid.Empty), new ProbeNote("hello")),
                current.Value.Value.Targets,
                cron,
                "UTC"),
            current.Value.Version);
    }

    private async Task<TaskScheduleId> CreateTaskAsync(Guid probe, string commandName = TouchName)
    {
        TestCaller delegating = await tree.CreateGrantedCallerAsync(Scope.RootId.Value, ScheduleProbePermissions.Touch.Permission);
        string arguments = TaskCommandFactory.ToArguments(new TouchProbeCommand(new(Guid.Empty), new ProbeNote("hello")));

        using IServiceScope scope = host.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(Scope.RootId.Value);

        var task = TaskSchedule.Create(commandName, arguments, [new TaskScheduleTarget(probe)], Cron, "UTC", delegating.Id);
        ITaskStore store = scope.ServiceProvider.GetRequiredService<ITaskStoreResolver>().For(TasksDbContext.Schema);
        store.AddTask(task);
        await store.SaveAsync(CancellationToken.None);

        return task.Id;
    }

    private async Task GrantAsync(params Sergin.SharedKernel.Domain.Securities.PermissionDefinition[] permissions) =>
        users.Current = await tree.CreateGrantedCallerAsync(Scope.RootId.Value, [.. permissions.Select(permission => permission.Permission)]);

    private async Task<string> GetAsync(string path, string? culture = null)
    {
        using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.Relative));

        if (culture is not null)
        {
            request.Headers.Add("Cookie", $".AspNetCore.Culture={Uri.EscapeDataString($"c={culture}|uic={culture}")}");
        }

        using HttpResponseMessage response = await client.SendAsync(request);

        string body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {response.StatusCode}: {body[..Math.Min(body.Length, 3000)]}");

        return body;
    }
}
