using System.Net;
using System.Reflection;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MudBlazor;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceProfiles.Commands.GetFirmwareOptions;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Pages;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The device profile list page kept alive the way a circuit keeps it: Blazor reuses the page for a navigation to the same route,
/// so a new query reaches the instance that is showing. <see cref="NavigateAsync"/> changes the location and the query values
/// follow; <see cref="RerenderAsync"/> sets the same parameters again, as a parent's re-render does. <see cref="Sent"/> counts the
/// requests the page and its list sent: a list built again sends its own.
/// </summary>
internal sealed class LiveDeviceProfileListPage : IAsyncDisposable
{
    private readonly AsyncServiceScope scope;
    private readonly HtmlRenderer renderer;
    private readonly HtmlRootComponent root;
    private readonly CountingDispatcher dispatcher;
    private readonly PageHost host;

    private LiveDeviceProfileListPage(
        AsyncServiceScope scope, HtmlRenderer renderer, HtmlRootComponent root, CountingDispatcher dispatcher, PageHost host)
    {
        this.scope = scope;
        this.renderer = renderer;
        this.root = root;
        this.dispatcher = dispatcher;
        this.host = host;
    }

    /// <summary>How many requests the page and its list have sent so far.</summary>
    public int Sent => dispatcher.Count;

    public static async Task<LiveDeviceProfileListPage> OpenAsync(IServiceProvider services, string link)
    {
        AsyncServiceScope scope = services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", Location(link));
        var dispatcher = new CountingDispatcher(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        var renderer = new HtmlRenderer(new Wrapped(scope.ServiceProvider, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());
        PageHost? captured = null;
        HtmlRootComponent root = await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<PageHost>(
            ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                [nameof(PageHost.Capture)] = (Action<PageHost>)(instance => captured = instance),
            })));

        return new LiveDeviceProfileListPage(scope, renderer, root, dispatcher, captured!);
    }

    /// <summary>What the page shows now.</summary>
    public Task<string> HtmlAsync() => renderer.Dispatcher.InvokeAsync(() => WebUtility.HtmlDecode(root.ToHtmlString()));

    /// <summary>Goes to <paramref name="link"/> on the same route: the location changes and the query values follow.</summary>
    public Task NavigateAsync(string link)
    {
        NavigationManager navigation = scope.ServiceProvider.GetRequiredService<NavigationManager>();

        return renderer.Dispatcher.InvokeAsync(() =>
        {
            typeof(NavigationManager).GetProperty(nameof(NavigationManager.Uri))!.SetValue(navigation, Location(link));
            typeof(NavigationManager).GetMethod("NotifyLocationChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(navigation, [false]);
        });
    }

    /// <summary>Holds the next lookup of the firmware options until <see cref="Gate.Release"/>: a slow lookup of an earlier link.</summary>
    public Gate HoldNextLookup()
    {
        var gate = new Gate();
        dispatcher.Gate = gate;

        return gate;
    }

    /// <summary>Sets the page's parameters again, unchanged, as a re-render of its parent does.</summary>
    public Task RerenderAsync() => renderer.Dispatcher.InvokeAsync(() => host.Page.SetParametersAsync(ParameterView.Empty));

    /// <summary>Waits until what the page shows satisfies <paramref name="done"/>; returns it.</summary>
    public async Task<string> UntilAsync(Func<string, bool> done, string because)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);

        while (true)
        {
            string html = await HtmlAsync();

            if (done(html))
            {
                return html;
            }

            Assert.True(DateTime.UtcNow < until, $"The page never showed: {because}.");
            await Task.Delay(25);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await renderer.DisposeAsync();
        await scope.DisposeAsync();
    }

    private static string Location(string link) => new Uri(new Uri("http://localhost"), link).ToString();

    private sealed class PageHost : ComponentBase
    {
        public DeviceProfileListPage Page { get; private set; } = default!;

        [Parameter]
        public Action<PageHost> Capture { get; set; } = default!;

        protected override void OnInitialized() => Capture(this);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<DeviceProfileListPage>(1);
            builder.AddComponentReferenceCapture(2, instance => Page = (DeviceProfileListPage)instance);
            builder.CloseComponent();
        }
    }

    private sealed class Wrapped(IServiceProvider inner, ISerginDispatcher dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
    }

    /// <summary>One request held on its way: it is held once claimed, goes on when released, and says when it has ended.</summary>
    internal sealed class Gate
    {
        private readonly TaskCompletionSource held = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int claimed;

        public Task Held => held.Task;

        public Task Finished => finished.Task;

        public void Release() => released.TrySetResult();

        internal bool TryClaim() => Interlocked.CompareExchange(ref claimed, 1, 0) == 0;

        internal async Task HoldAsync()
        {
            held.TrySetResult();
            await released.Task;
        }

        internal void End() => finished.TrySetResult();
    }

    private sealed class CountingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        private int count;

        public Gate? Gate { get; set; }

        public int Count => Volatile.Read(ref count);

        public async Task<ErrorOr<TResponse>> SendAsync<TResponse>(IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref count);

            if (request is GetFirmwareVersionOptionsQueryCommand && Gate is { } gate && gate.TryClaim())
            {
                await gate.HoldAsync();
                ErrorOr<TResponse> answer = await inner.SendAsync(request, cancellationToken);
                gate.End();

                return answer;
            }

            return await inner.SendAsync(request, cancellationToken);
        }

        public Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref count);

            return inner.SendVersionedAsync(request, expected, cancellationToken);
        }
    }
}
