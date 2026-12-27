#pragma warning disable BL0006 // The render tree frames are the only way to read what a page shows without a browser.
using ErrorOr;
using MediatR;
using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.GetPresence;
using Sergin.MeterMinder.Connector.Domain.CosemRequests;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// A <see cref="CosemPage"/> kept alive the way a circuit keeps it: it renders, receives clicks and new parameters (a new
/// <c>obis</c> is what navigation does; a new device id is what opening another device does), and re-renders on its own as its
/// requests change. <see cref="HtmlAsync"/> serializes what it currently shows and remembers each <c>data-command</c> button's
/// click handler and each <c>data-field</c> input's input handler. There is no browser: the time zone store answers at once,
/// UTC unless the test gives a zone.
/// </summary>
internal sealed class LiveCosemPage : IAsyncDisposable
{
    private readonly AsyncServiceScope scope;
    private readonly PageRenderer renderer;
    private readonly int rootId;
    private readonly Dictionary<string, ulong> clicks = [];
    private readonly Dictionary<string, ulong> inputs = [];
    private Guid device;

    private LiveCosemPage(AsyncServiceScope scope, PageRenderer renderer, Guid device, int rootId, HoldingDispatcher dispatcher)
    {
        Dispatcher = dispatcher;
        this.scope = scope;
        this.renderer = renderer;
        this.device = device;
        this.rootId = rootId;
    }

    /// <summary>The dispatcher the page reads and sends through; it can hold one answer of the requests query.</summary>
    public HoldingDispatcher Dispatcher { get; }

    /// <summary>Re-reads the requests as a result signal or a poll tick does.</summary>
    public Task RefreshAsync() => renderer.Dispatcher.InvokeAsync(() => renderer.Page.RefreshNowAsync());

    /// <summary>Reads whether the device is connected, as a tick of the page's 15 seconds does.</summary>
    public Task RefreshPresenceAsync() => renderer.Dispatcher.InvokeAsync(() => renderer.Page.RefreshPresenceAsync());

    /// <summary>Does so on each tick of a timer of the test's own, until the page is disposed.</summary>
    public async Task PollPresenceEveryAsync(TimeSpan interval)
    {
        using var timer = new PeriodicTimer(interval);
        await renderer.Dispatcher.InvokeAsync(() => renderer.Page.PollPresenceAsync(timer));
    }

    /// <summary>Presses the header's Reload.</summary>
    public Task ReloadAsync() => renderer.Dispatcher.InvokeAsync(() => renderer.Page.ReloadAsync());

    /// <summary>Disposes the page alone, as a circuit that dies does; the renderer and scope stay until <see cref="DisposeAsync"/>.</summary>
    public Task DisposePageAsync() => renderer.Dispatcher.InvokeAsync(() => renderer.Page.DisposeAsync().AsTask());

    /// <summary>The page's circuit services, such as its snackbar.</summary>
    public IServiceProvider Services => scope.ServiceProvider;

    /// <summary>Errors the page's renderer was handed (an event handler or render that threw).</summary>
    public IReadOnlyList<Exception> Errors => renderer.Errors;

    public static async Task<LiveCosemPage> OpenAsync(
        IServiceProvider services, Guid device, IUserContext caller, Guid scopeId, string? obis, TimeZoneInfo? zone = null,
        IDialogService? dialogs = null)
    {
        AsyncServiceScope scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", Location(device, obis));

        var dispatcher = new HoldingDispatcher(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        var renderer = new PageRenderer(
            new FixedZone(scope.ServiceProvider, dispatcher, zone ?? TimeZoneInfo.Utc, dialogs), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        int rootId = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            int id = renderer.AddPage();
            await renderer.SetParametersAsync(id, Parameters(device));

            return id;
        });

        return new LiveCosemPage(scope, renderer, device, rootId, dispatcher);
    }

    /// <summary>Selects another object, as navigating to its <c>obis</c> does: the location changes and the query value follows.</summary>
    public async Task SelectAsync(string obis, int? classId = null)
    {
        NavigationManager navigation = scope.ServiceProvider.GetRequiredService<NavigationManager>();

        await renderer.Dispatcher.InvokeAsync(() =>
        {
            typeof(NavigationManager).GetProperty(nameof(NavigationManager.Uri))!.SetValue(navigation, Location(device, obis, classId));
            typeof(NavigationManager).GetMethod("NotifyLocationChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(navigation, [false]);
        });

        // The query value reaches the page through the renderer: wait until the page shows the object.
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        string shown = classId is null ? $"data-command=\"{obis}:" : $"data-object=\"{classId}:{obis}\"";
        while (!(await HtmlAsync()).Contains(shown, StringComparison.Ordinal))
        {
            Assert.True(DateTime.UtcNow < until, $"The page never selected {obis}.");
            await Task.Delay(25);
        }
    }

    /// <summary>Opens another device on the same page, as following a link to it does: the route's id changes.</summary>
    public async Task SwitchDeviceAsync(Guid other)
    {
        device = other;
        await renderer.Dispatcher.InvokeAsync(() => renderer.SetParametersAsync(rootId, Parameters(other)));
    }

    /// <summary>Types <paramref name="text"/> into the input marked <c>data-field="<paramref name="field"/>"</c>, as a keystroke does.</summary>
    public async Task TypeAsync(string field, string text)
    {
        await HtmlAsync();

        await renderer.Dispatcher.InvokeAsync(() =>
            renderer.DispatchEventAsync(inputs[field], null, new ChangeEventArgs { Value = text }));
    }

    /// <summary>What the page shows now.</summary>
    public Task<string> HtmlAsync() => renderer.Dispatcher.InvokeAsync(() =>
    {
        clicks.Clear();
        inputs.Clear();
        var html = new StringBuilder();
        renderer.Write(html, rootId, clicks, inputs);

        return WebUtility.HtmlDecode(html.ToString());
    });

    /// <summary>The element of the button <paramref name="command"/>, or null when the page shows none.</summary>
    public async Task<string?> ButtonAsync(string command)
    {
        string html = await HtmlAsync();
        string marker = $"data-command=\"{command}\"";
        int at = html.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        int open = html.LastIndexOf("<button", at, StringComparison.Ordinal);
        int close = html.IndexOf("</button>", at, StringComparison.Ordinal);

        return html[open..close];
    }

    /// <summary>Clicks the button <paramref name="command"/>; the task ends when the page's handler does (a read ends with its run).</summary>
    public async Task<Task> ClickAsync(string command)
    {
        await HtmlAsync();

        return renderer.Dispatcher.InvokeAsync(() =>
            renderer.DispatchEventAsync(clicks[command], null, new MouseEventArgs()));
    }

    public async ValueTask DisposeAsync()
    {
        await renderer.Dispatcher.InvokeAsync(() => renderer.DisposeAsync().AsTask());
        await scope.DisposeAsync();
    }

    private static string Location(Guid device, string? obis, int? classId = null) =>
        $"http://localhost/cn/devices/{device}/cosem{(obis is null ? string.Empty : "?obis=" + obis)}{(classId is null ? string.Empty : "&class=" + classId)}";

    private static ParameterView Parameters(Guid device) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(CosemPage.DeviceId)] = device });

    private sealed class FixedZone(IServiceProvider inner, ISerginDispatcher dispatcher, TimeZoneInfo zone, IDialogService? dialogs) : IServiceProvider
    {
        private readonly IUiTimeZoneStore zones = new Zone(zone);

        public object? GetService(Type serviceType)
        {
            if (serviceType == typeof(IUiTimeZoneStore))
            {
                return zones;
            }

            if (serviceType == typeof(IDialogService) && dialogs is not null)
            {
                return dialogs;
            }

            return serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
        }
    }

    /// <summary>
    /// The page's dispatcher. Armed, it holds the first requests-query answer that carries a succeeded current request (the
    /// end of a run) until released: that re-read finishes late, after the page has gone on. It remembers the presence queries,
    /// and can hold the answer of one of them or give another one.
    /// </summary>
    internal sealed class HoldingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource presenceHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private TaskCompletionSource? presenceHold;
        private int armed;

        /// <summary>The devices whose connection was asked for, in order.</summary>
        public ConcurrentQueue<Guid> PresenceReads { get; } = [];

        /// <summary>In place of the presence query's own answer; it may throw.</summary>
        public Func<Error>? PresenceAnswer { get; set; }

        /// <summary>Ends when a presence answer is being held.</summary>
        public Task PresenceHeld => presenceHeld.Task.WaitAsync(TimeSpan.FromSeconds(30));

        /// <summary>Holds the next presence answer until the returned source is completed.</summary>
        public TaskCompletionSource HoldNextPresence() =>
            presenceHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Ends when an answer is being held.</summary>
        public Task Held => held.Task;

        /// <summary>Holds the next answer that carries the end of a run.</summary>
        public void Arm() => Volatile.Write(ref armed, 1);

        /// <summary>Lets the held answer go on.</summary>
        public void Release() => released.TrySetResult();

        public async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default)
        {
            if (request is GetDevicePresenceQueryCommand presence)
            {
                PresenceReads.Enqueue(presence.DmDeviceId);

                if (PresenceAnswer is not null)
                {
                    return PresenceAnswer();
                }
            }

            ErrorOr<TResponse> answer = await inner.SendAsync(request, cancellationToken);

            if (request is GetDevicePresenceQueryCommand && presenceHold is { } waiting)
            {
                presenceHold = null;
                presenceHeld.TrySetResult();
                await waiting.Task;
            }

            if (answer.IsError
                || answer.Value is not CosemRequestsResponse { Current.Status: CosemRequestStatus.Succeeded }
                || Interlocked.CompareExchange(ref armed, 0, 1) != 1)
            {
                return answer;
            }

            held.TrySetResult();
            await released.Task;

            return answer;
        }

        public Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default) =>
            inner.SendVersionedAsync(request, expected, cancellationToken);
    }

    private sealed class Zone(TimeZoneInfo zone) : IUiTimeZoneStore
    {
        public ValueTask<TimeZoneInfo> GetTimeZoneAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(zone);
    }

    private sealed class PageRenderer(IServiceProvider services, ILoggerFactory loggers) : Renderer(services, loggers)
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public List<Exception> Errors { get; } = [];

        public CosemPage Page { get; private set; } = default!;

        public int AddPage()
        {
            Page = (CosemPage)InstantiateComponent(typeof(CosemPage));

            return AssignRootComponentId(Page);
        }

        public Task SetParametersAsync(int id, ParameterView parameters) => RenderRootComponentAsync(id, parameters);

        // Writes the component's current tree as HTML, down through its child components; remembers each data-command
        // button's click handler and each data-field input's input handler.
        public void Write(StringBuilder html, int componentId, Dictionary<string, ulong> handlers, Dictionary<string, ulong> inputs)
        {
            ArrayRange<RenderTreeFrame> range = GetCurrentRenderTreeFrames(componentId);
            WriteFrames(html, range.Array, 0, range.Count, handlers, inputs);
        }

        protected override void HandleException(Exception exception) => Errors.Add(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        private void WriteFrames(
            StringBuilder html, RenderTreeFrame[] frames, int start, int end, Dictionary<string, ulong> handlers, Dictionary<string, ulong> inputs)
        {
            int at = start;
            while (at < end)
            {
                RenderTreeFrame frame = frames[at];
                switch (frame.FrameType)
                {
                    case RenderTreeFrameType.Element:
                        int stop = at + frame.ElementSubtreeLength;
                        int child = at + 1;
                        string? command = null;
                        string? field = null;
                        string? obis = null;
                        ulong click = 0;
                        ulong input = 0;
                        html.Append('<').Append(frame.ElementName);
                        for (; child < stop && frames[child].FrameType == RenderTreeFrameType.Attribute; child++)
                        {
                            RenderTreeFrame attribute = frames[child];
                            if (attribute.AttributeName == "data-command")
                            {
                                command = attribute.AttributeValue?.ToString();
                            }

                            // A tree item goes by its object: "select:{obis}:{class}".
                            if (attribute.AttributeName == "data-obis")
                            {
                                obis = attribute.AttributeValue?.ToString();
                            }

                            if (attribute.AttributeName == "data-class" && obis is not null)
                            {
                                command = $"select:{obis}:{attribute.AttributeValue}";
                            }

                            if (attribute.AttributeName == "data-field")
                            {
                                field = attribute.AttributeValue?.ToString();
                            }

                            if (attribute.AttributeName == "onclick")
                            {
                                click = attribute.AttributeEventHandlerId;
                            }

                            if (attribute.AttributeName is "oninput" or "onchange" && input == 0)
                            {
                                input = attribute.AttributeEventHandlerId;
                            }

                            if (attribute.AttributeValue is string or bool or int)
                            {
                                html.Append(' ').Append(attribute.AttributeName).Append("=\"").Append(attribute.AttributeValue).Append('"');
                            }
                        }

                        if (command is not null && click != 0)
                        {
                            handlers[command] = click;
                        }

                        if (field is not null && input != 0)
                        {
                            inputs[field] = input;
                        }

                        html.Append('>');
                        WriteFrames(html, frames, child, stop, handlers, inputs);
                        html.Append("</").Append(frame.ElementName).Append('>');
                        at = stop;
                        break;
                    case RenderTreeFrameType.Text:
                        html.Append(frame.TextContent);
                        at++;
                        break;
                    case RenderTreeFrameType.Markup:
                        html.Append(frame.MarkupContent);
                        at++;
                        break;
                    case RenderTreeFrameType.Component:
                        Write(html, frame.ComponentId, handlers, inputs);
                        at += frame.ComponentSubtreeLength;
                        break;
                    default:
                        at++;
                        break;
                }
            }
        }
    }
}
