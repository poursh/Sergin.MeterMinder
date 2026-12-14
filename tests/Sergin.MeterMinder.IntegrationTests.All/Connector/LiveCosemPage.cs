#pragma warning disable BL0006 // The render tree frames are the only way to read what a page shows without a browser.
using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.SharedKernel.Application.Securities.Authorization;
using Sergin.SharedKernel.Application.Securities.Users;
using Sergin.SharedKernel.Presentation.Blazor.TimeZones;

namespace Sergin.MeterMinder.IntegrationTests.All.Connector;

/// <summary>
/// A <see cref="CosemPage"/> kept alive the way a circuit keeps it: it renders, receives clicks and new parameters (a new
/// <c>obis</c> is what navigation does), and re-renders on its own as its requests change. <see cref="Html"/> serializes what
/// it currently shows and remembers each <c>data-command</c> button's click handler. There is no browser: the time zone store
/// answers UTC at once.
/// </summary>
internal sealed class LiveCosemPage : IAsyncDisposable
{
    private readonly AsyncServiceScope scope;
    private readonly PageRenderer renderer;
    private readonly Guid device;
    private readonly int rootId;
    private readonly Dictionary<string, ulong> clicks = [];

    private LiveCosemPage(AsyncServiceScope scope, PageRenderer renderer, Guid device, int rootId)
    {
        this.scope = scope;
        this.renderer = renderer;
        this.device = device;
        this.rootId = rootId;
    }

    /// <summary>Errors the page's renderer was handed (an event handler or render that threw).</summary>
    public IReadOnlyList<Exception> Errors => renderer.Errors;

    public static async Task<LiveCosemPage> OpenAsync(
        IServiceProvider services, Guid device, IUserContext caller, Guid scopeId, string? obis)
    {
        AsyncServiceScope scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<UserContextAccessor>().Current = caller;
        scope.ServiceProvider.GetRequiredService<IAuthorizationScopeContext>().Set(scopeId);
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", Location(device, obis));

        var renderer = new PageRenderer(new FixedZone(scope.ServiceProvider), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        int rootId = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            int id = renderer.AddPage();
            await renderer.SetParametersAsync(id, Parameters(device));

            return id;
        });

        return new LiveCosemPage(scope, renderer, device, rootId);
    }

    /// <summary>Selects another object, as navigating to its <c>obis</c> does: the location changes and the query value follows.</summary>
    public async Task SelectAsync(string obis)
    {
        NavigationManager navigation = scope.ServiceProvider.GetRequiredService<NavigationManager>();

        await renderer.Dispatcher.InvokeAsync(() =>
        {
            typeof(NavigationManager).GetProperty(nameof(NavigationManager.Uri))!.SetValue(navigation, Location(device, obis));
            typeof(NavigationManager).GetMethod("NotifyLocationChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(navigation, [false]);
        });

        // The query value reaches the page through the renderer: wait until the page shows the object.
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (!(await HtmlAsync()).Contains($"data-command=\"{obis}:", StringComparison.Ordinal))
        {
            Assert.True(DateTime.UtcNow < until, $"The page never selected {obis}.");
            await Task.Delay(25);
        }
    }

    /// <summary>What the page shows now.</summary>
    public Task<string> HtmlAsync() => renderer.Dispatcher.InvokeAsync(() =>
    {
        clicks.Clear();
        var html = new StringBuilder();
        renderer.Write(html, rootId, clicks);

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

    private static string Location(Guid device, string? obis) =>
        $"http://localhost/cn/devices/{device}/cosem{(obis is null ? string.Empty : "?obis=" + obis)}";

    private static ParameterView Parameters(Guid device) =>
        ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(CosemPage.DeviceId)] = device });

    private sealed class FixedZone(IServiceProvider inner) : IServiceProvider
    {
        private readonly IUiTimeZoneStore zones = new UtcZone();

        public object? GetService(Type serviceType) => serviceType == typeof(IUiTimeZoneStore) ? zones : inner.GetService(serviceType);
    }

    private sealed class UtcZone : IUiTimeZoneStore
    {
        public ValueTask<TimeZoneInfo> GetTimeZoneAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(TimeZoneInfo.Utc);
    }

    private sealed class PageRenderer(IServiceProvider services, ILoggerFactory loggers) : Renderer(services, loggers)
    {
        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        public List<Exception> Errors { get; } = [];

        public int AddPage() => AssignRootComponentId(InstantiateComponent(typeof(CosemPage)));

        public Task SetParametersAsync(int id, ParameterView parameters) => RenderRootComponentAsync(id, parameters);

        // Writes the component's current tree as HTML, down through its child components; remembers each data-command
        // button's click handler.
        public void Write(StringBuilder html, int componentId, Dictionary<string, ulong> handlers)
        {
            ArrayRange<RenderTreeFrame> range = GetCurrentRenderTreeFrames(componentId);
            WriteFrames(html, range.Array, 0, range.Count, handlers);
        }

        protected override void HandleException(Exception exception) => Errors.Add(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        private void WriteFrames(StringBuilder html, RenderTreeFrame[] frames, int start, int end, Dictionary<string, ulong> handlers)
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
                        ulong click = 0;
                        html.Append('<').Append(frame.ElementName);
                        for (; child < stop && frames[child].FrameType == RenderTreeFrameType.Attribute; child++)
                        {
                            RenderTreeFrame attribute = frames[child];
                            if (attribute.AttributeName == "data-command")
                            {
                                command = attribute.AttributeValue?.ToString();
                            }

                            if (attribute.AttributeName == "onclick")
                            {
                                click = attribute.AttributeEventHandlerId;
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

                        html.Append('>');
                        WriteFrames(html, frames, child, stop, handlers);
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
                        Write(html, frame.ComponentId, handlers);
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
