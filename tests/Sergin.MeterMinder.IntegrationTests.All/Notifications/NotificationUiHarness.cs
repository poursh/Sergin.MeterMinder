using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.Administration.Notifications.Application;
using Sergin.Administration.Notifications.Domain.Notifications;
using Sergin.Administration.Notifications.Presentation.Blazor;
using Sergin.Administration.Notifications.Presentation.Blazor.Notifications.Components;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain.Users;
using Sergin.SharedKernel.Modules;
using Sergin.SharedKernel.Presentation.Blazor.Layout;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

/// <summary>
/// Renders one of the notification components in process, the way the activity indicator's tests do: the shell tests have
/// no interactive renderer, so the first-render start is driven by hand (<c>StartAsync</c>), and what the panel looks
/// like in a browser is the headless walk's. Notifications it raises are addressed to one user, never to an audience, so
/// they stay out of every other test's reach (the binding rule in <see cref="NotificationReachTests"/>).
/// </summary>
internal static class NotificationUiHarness
{
    public const string Kind = "sys.task.succeeded";

    public static Task RenderAsync<TComponent>(
        WebApplicationFactory<Program> host,
        IUserContext user,
        Func<TComponent, Func<string>, IServiceProvider, Task> act)
        where TComponent : NotificationLiveComponent =>
        RenderAsync<TComponent>(host, user, (component, _, html, services) => act(component, html, services));

    /// <summary>
    /// Renders <typeparamref name="TComponent"/> inside the app bar panel's context for the inbox section
    /// (<see cref="NotificationsAppBar.Sections"/>), as the panel cascades it; the probe records what the component told it.
    /// </summary>
    public static async Task RenderAsync<TComponent>(
        WebApplicationFactory<Program> host,
        IUserContext user,
        Func<TComponent, PanelProbe, Func<string>, IServiceProvider, Task> act)
        where TComponent : NotificationLiveComponent
    {
        await RenderPairAsync<TComponent, TComponent>(host, user, single: true, (component, _, panel, html, services) => act(component, panel, html, services));
    }

    /// <summary>
    /// Renders the panel's watcher and the banner side by side in one circuit-shaped scope, as the shell does, so they
    /// share that scope's <see cref="NotificationSummarySource"/>.
    /// </summary>
    public static Task RenderWatcherAndBannerAsync(
        WebApplicationFactory<Program> host,
        IUserContext user,
        Func<NotificationPanelWatcher, NotificationBanner, PanelProbe, Func<string>, IServiceProvider, Task> act) =>
        RenderPairAsync(host, user, single: false, act);

    /// <summary>Renders the panel's watcher and its actions in one circuit-shaped scope, both inside the section's context.</summary>
    public static Task RenderWatcherAndActionsAsync(
        WebApplicationFactory<Program> host,
        IUserContext user,
        Func<NotificationPanelWatcher, NotificationPanelActions, PanelProbe, Func<string>, IServiceProvider, Task> act,
        Func<IServiceProvider, Task>? prepare = null) =>
        RenderPairAsync(host, user, single: false, act, prepare);

    private static async Task RenderPairAsync<TFirst, TSecond>(
        WebApplicationFactory<Program> host,
        IUserContext user,
        bool single,
        Func<TFirst, TSecond, PanelProbe, Func<string>, IServiceProvider, Task> act,
        Func<IServiceProvider, Task>? prepare = null)
        where TFirst : NotificationLiveComponent
        where TSecond : NotificationLiveComponent
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = user;
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", "http://localhost/dm/devices");
        await using var renderer = new HtmlRenderer(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        var panel = new PanelProbe(NotificationsAppBar.Sections[0]);

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            if (prepare is not null)
            {
                await prepare(scope.ServiceProvider);
            }

            TFirst? first = null;
            TSecond? second = null;
            RenderFragment components = builder =>
            {
                builder.OpenComponent<TFirst>(0);
                builder.AddComponentReferenceCapture(1, instance => first = (TFirst)instance);
                builder.CloseComponent();

                if (!single)
                {
                    builder.OpenComponent<TSecond>(2);
                    builder.AddComponentReferenceCapture(3, instance => second = (TSecond)instance);
                    builder.CloseComponent();
                }
            };
            RenderFragment content = builder =>
            {
                builder.OpenComponent<MudPopoverProvider>(0);
                builder.CloseComponent();
                builder.OpenComponent<CascadingValue<SerginAppBarPanelSectionContext>>(1);
                builder.AddComponentParameter(2, nameof(CascadingValue<SerginAppBarPanelSectionContext>.Value), panel.Context);
                builder.AddComponentParameter(3, nameof(CascadingValue<SerginAppBarPanelSectionContext>.IsFixed), true);
                builder.AddComponentParameter(4, nameof(CascadingValue<SerginAppBarPanelSectionContext>.ChildContent), components);
                builder.CloseComponent();
            };

            HtmlRootComponent root = await renderer.RenderComponentAsync<FragmentHost>(
                ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(FragmentHost.Content)] = content }));
            string Html() => WebUtility.HtmlDecode(root.ToHtmlString());

            await act(first!, single ? (TSecond)(object)first! : second!, panel, Html, scope.ServiceProvider);
        });
    }

    /// <summary>Raises a notification addressed to <paramref name="user"/>, the way the consumer stores one.</summary>
    public static async Task<Guid> RaiseAsync(
        WebApplicationFactory<Program> host,
        UserId user,
        NotificationImportance importance = NotificationImportance.Normal,
        DateTime? raisedAtUtc = null,
        string? href = null,
        (string Schema, string Root, Guid Id)? subject = null,
        string task = "probe",
        string target = "1")
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        var notification = Notification.Raise(
            Guid.CreateVersion7(), Kind, user, null, null, null,
            [NotificationArgument.Data("Task", task), NotificationArgument.Data("Target", target)],
            subject?.Schema, subject?.Root, subject?.Id, href,
            importance, raisedAtUtc ?? DateTime.UtcNow, null);

        scope.ServiceProvider.GetRequiredService<INotificationRepository>().Insert(notification);
        await scope.ServiceProvider.GetRequiredService<INotificationsUnitOfWork>().SaveChangesAsync();

        return notification.Id.Value;
    }

    /// <summary>Waits, bounded, for the rendered markup to satisfy <paramref name="condition"/>.</summary>
    public static async Task WaitForAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 60 && !condition(); attempt++)
        {
            await Task.Delay(100);
        }
    }

    /// <summary>
    /// The app bar panel's context for one section, as the panel builds it, recording what the section's components
    /// told it: the last report, whether the section is hidden, and how often a body closed the panel.
    /// </summary>
    internal sealed class PanelProbe
    {
        private int closes;

        public PanelProbe(SerginAppBarPanelSection section) =>
            Context = new SerginAppBarPanelSectionContext(section, () => IsOpen, () => Task.CompletedTask, () =>
            {
                Interlocked.Increment(ref closes);
                return Task.CompletedTask;
            });

        public SerginAppBarPanelSectionContext Context { get; }

        public bool IsOpen { get; set; }

        /// <summary>The last report, or null when none was made since the section was last hidden.</summary>
        public (bool Attention, string? Label)? Report => Context.HasReported ? (Context.Attention, Context.Label) : null;

        /// <summary>Whether the section's last read failed and it asked to be hidden.</summary>
        public bool Hidden => Context.IsHidden;

        public int Closes => Volatile.Read(ref closes);
    }

    private sealed class FragmentHost : ComponentBase
    {
        [Parameter]
        public RenderFragment? Content { get; set; }

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) => builder.AddContent(0, Content);
    }
}
