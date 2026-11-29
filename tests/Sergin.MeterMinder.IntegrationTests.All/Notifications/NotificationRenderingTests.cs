using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Application.Configurations.Notifications;
using Sergin.Administration.Notifications.Application.Contracts.Notifications.Commands.GetMine;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.MeterMinder.DeviceManagement.Presentation.Blazor.Devices;
using Sergin.MeterMinder.IntegrationTests.All.Authorization;
using Sergin.MeterMinder.IntegrationTests.All.Localization;
using Sergin.SharedKernel.Application;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Localizations.Common;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Tasks;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// The inbox renders in the reader's culture: the kind's declared texts with the stored arguments, a text argument
/// translated first and a data argument shown as stored; an administrator message shows what was typed; a kind the
/// catalog no longer knows shows the generic text. Like <see cref="NotificationReachTests"/>, it raises audience
/// notifications only inside its own <see cref="RbacScenario"/> tree, never to the real Root (the rule stated there).
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationRenderingTests(SerginWebApiFactory<Program> factory) : IAsyncLifetime
{
    private readonly TestTranslationStore store = new();

    private WebApplicationFactory<Program> host = default!;

    public Task InitializeAsync()
    {
        host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ITranslationStore>(store)));

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await host.DisposeAsync();

    [Fact]
    public async Task Render_TextArgumentInReaderCulture()
    {
        store.Set("fa", TaskTexts.Notifications.SucceededTitle.Key.Value, "کار تمام شد", TaskTexts.Notifications.SucceededTitle.Default);
        store.Set("fa", TaskTexts.Notifications.SucceededBody.Key.Value, "{Task} تمام شد. رکوردها: {Target}.", TaskTexts.Notifications.SucceededBody.Default);
        store.Set("fa", DeviceUiTexts.ReadProfile.Key.Value, "خواندن پروفایل", DeviceUiTexts.ReadProfile.Default);
        await host.Services.GetRequiredService<ITranslationCache>().EnsureLoadedAsync("fa", CancellationToken.None);

        TestCaller reader = new();
        Guid id = await RaiseAsync(reader.Id, TaskNotifications.Succeeded.Name,
            [NotificationArguments.Text("Task", DeviceUiTexts.ReadProfile), NotificationArgument.Data("Target", "MTR-1")]);

        InboxItem persian;
        using (new CultureScope("fa"))
        {
            persian = await SingleAsync(reader, id);
        }

        InboxItem english;
        using (new CultureScope("en"))
        {
            english = await SingleAsync(reader, id);
        }

        Assert.Equal("کار تمام شد", persian.Title);
        Assert.Equal("خواندن پروفایل تمام شد. رکوردها: MTR-1.", persian.Body);
        Assert.Equal("Task finished", english.Title);
        Assert.Equal("Read profile finished. Records: MTR-1.", english.Body);
        Assert.Equal(TaskNotifications.Succeeded.Name, english.Kind);
    }

    [Fact]
    public async Task Render_FailedTask_ErrorCodeWithADeclaredText_InReaderCulture_ElseTheDescription()
    {
        store.Set("fa", TaskTexts.Notifications.FailedBody.Key.Value, "{Task} ناموفق بود. رکوردها: {Target}. {Error}", TaskTexts.Notifications.FailedBody.Default);
        store.Set("fa", ErrorTexts.NotFound.Detail.Key.Value, "رکورد پیدا نشد.", ErrorTexts.NotFound.Detail.Default);
        await host.Services.GetRequiredService<ITranslationCache>().EnsureLoadedAsync("fa", CancellationToken.None);

        TestCaller reader = new();
        Guid declared = await RaiseAsync(reader.Id, TaskNotifications.Failed.Name,
        [
            NotificationArgument.Data("Task", "probe"), NotificationArgument.Data("Target", "MTR-1"),
            NotificationArgument.Data("Error", "The English description."), NotificationArgument.Data("ErrorCode", "General.NotFound"),
        ]);
        Guid undeclared = await RaiseAsync(reader.Id, TaskNotifications.Failed.Name,
        [
            NotificationArgument.Data("Task", "probe"), NotificationArgument.Data("Target", "MTR-2"),
            NotificationArgument.Data("Error", "Meter did not answer."), NotificationArgument.Data("ErrorCode", "Probe.NoAnswer"),
        ]);

        InboxItem persian;
        InboxItem fallback;
        using (new CultureScope("fa"))
        {
            persian = await SingleAsync(reader, declared);
            fallback = await SingleAsync(reader, undeclared);
        }

        Assert.Equal("probe ناموفق بود. رکوردها: MTR-1. رکورد پیدا نشد.", persian.Body);
        Assert.Equal("probe ناموفق بود. رکوردها: MTR-2. Meter did not answer.", fallback.Body);
    }

    [Fact]
    public async Task Render_UnknownKind_FallsBack()
    {
        TestCaller reader = new();
        Guid id = await RaiseAsync(reader.Id, "zz.removed-module.happened", [NotificationArgument.Data("Name", "x")]);

        InboxItem item;
        using (new CultureScope("en"))
        {
            item = await SingleAsync(reader, id);
        }

        Assert.Equal(NotificationTexts.UnknownKind.Default, item.Title);
        Assert.Null(item.Body);
        Assert.Equal("zz.removed-module.happened", item.Kind);
    }

    [Fact]
    public async Task Render_Message_ShowsTheStoredTitleAndBody()
    {
        RbacScenario tree = await RbacScenario.BuildAsync(host);
        TestCaller reader = await tree.CreateGrantedCallerAsync(tree.North, RbacScenario.Read);

        Guid id;
        await using (AsyncServiceScope scope = host.Services.CreateAsyncScope())
        {
            string path = (await scope.ServiceProvider.GetRequiredService<IScopePathResolver>()
                .GetPathAsync(tree.North))!;
            var message = Notification.CreateMessage(
                tree.North, path, new MessageTitle("Maintenance {tonight}"), new MessageBody("North goes down at 22:00."),
                NotificationImportance.Normal, null, DateTime.UtcNow);
            id = message.Id.Value;

            scope.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(message);
            await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();
        }

        InboxItem item;
        using (new CultureScope("en"))
        {
            item = await SingleAsync(reader, id);
        }

        Assert.Equal("Maintenance {tonight}", item.Title);
        Assert.Equal("North goes down at 22:00.", item.Body);
    }

    private async Task<InboxItem> SingleAsync(TestCaller reader, Guid id)
    {
        ListQueryResponse<InboxItem> inbox = await new RbacScenario(host).SendAsync(
            new GetMyInboxQueryCommand(Paggination.Create(50, 1)), reader);

        return Assert.Single(inbox.Data, item => item.Id == id);
    }

    private async Task<Guid> RaiseAsync(UserId reader, string kind, IReadOnlyList<NotificationArgument> arguments)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        var notification = Notification.Raise(
            Guid.CreateVersion7(), kind, reader, null, null, null, arguments, null, null, null, null,
            NotificationImportance.Normal, DateTime.UtcNow, null);

        scope.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(notification);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();

        return notification.Id.Value;
    }
}
