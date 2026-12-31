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
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Create;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.GetOne;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.ConnectionProfiles.Commands.Update;
using Sergin.MeterMinder.DeviceCommunication.Domain.ConnectionProfiles;
using Sergin.SharedKernel.Application.Concurrency;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.IntegrationTests;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views.Parts;
using Sergin.SharedKernel.Presentation.Blazor.Dispatching;
using Sergin.SharedKernel.Presentation.Blazor.Views;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>
/// The generated edit form of a connection profile and its optional limit: it shows and sends the stored one, and an emptied
/// box keeps it.
/// </summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class ConnectionProfileFormTests(SerginWebApiFactory<Program> factory)
{
    private const string Limit = nameof(UpdateConnectionProfileCommand.MaxParallelAssociations);

    [Fact]
    public async Task Edit_form_shows_and_sends_the_stored_limit()
    {
        Guid id = await CreateAsync(limit: 8);

        // What is sent is checked, not only what is stored: leaving the limit out would store the same.
        UpdateConnectionProfileCommand sent = await SaveAsync(id, (html, _) =>
            Assert.Contains("value=\"8\"", InputOf(html, "Meters served at once behind a gateway"), StringComparison.Ordinal));

        Assert.Equal(8, sent.MaxParallelAssociations);
        Assert.Equal(8, await StoredLimitAsync(id));
    }

    [Fact]
    public async Task Edit_form_with_an_emptied_limit_keeps_the_stored_one()
    {
        Guid id = await CreateAsync(limit: 8);

        UpdateConnectionProfileCommand sent = await SaveAsync(id, (_, values) => values.Set(Limit, null));

        Assert.Null(sent.MaxParallelAssociations);
        Assert.Equal(8, await StoredLimitAsync(id));
    }

    [Fact]
    public async Task Edit_form_shows_and_sends_the_stored_time_zone()
    {
        Guid id = await CreateAsync(limit: 1, zone: "Asia/Tehran");

        UpdateConnectionProfileCommand sent = await SaveAsync(id, (html, _) =>
            Assert.Contains("value=\"Asia/Tehran\"", InputOf(html, "Clock time zone"), StringComparison.Ordinal));

        Assert.Equal("Asia/Tehran", sent.ClockTimeZone);
        Assert.Equal("Asia/Tehran", (await StoredAsync(id)).ClockTimeZone);
    }

    [Fact]
    public async Task Edit_form_with_an_emptied_time_zone_clears_it()
    {
        Guid id = await CreateAsync(limit: 1, zone: "Asia/Tehran");

        await SaveAsync(id, (_, values) => values.Set(nameof(UpdateConnectionProfileCommand.ClockTimeZone), string.Empty));

        Assert.Null((await StoredAsync(id)).ClockTimeZone);
    }

    // The markup of the field with the label, from the end of the field before it.
    private static string InputOf(string html, string label)
    {
        int at = html.IndexOf(label, StringComparison.Ordinal);
        Assert.True(at >= 0, $"The form has no field {label}.");

        return html[html.LastIndexOf("<input", at, StringComparison.Ordinal)..at];
    }

    // Opens the edit form as its page does, lets the test look at it and change its values, and presses Save.
    private async Task<UpdateConnectionProfileCommand> SaveAsync(Guid id, Action<string, GeneratedFormValues> edit)
    {
        await using AsyncServiceScope scope = factory.Services.CreateAsyncScope();
        ((IHostEnvironmentNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>())
            .Initialize("http://localhost/", $"http://localhost/dc/connection-profiles/{id}/edit");
        RecordingDispatcher dispatcher = new(scope.ServiceProvider.GetRequiredService<ISerginDispatcher>());
        await using var renderer = new HtmlRenderer(
            new FormServices(scope.ServiceProvider, dispatcher), scope.ServiceProvider.GetRequiredService<ILoggerFactory>());

        await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SerginGeneratedFormView<ConnectionProfile>? form = null;
            HtmlRootComponent page = await renderer.RenderComponentAsync<FormHost>(ParameterView.FromDictionary(
                new Dictionary<string, object?>
                {
                    [nameof(FormHost.Id)] = id,
                    [nameof(FormHost.OnForm)] = (Action<SerginGeneratedFormView<ConnectionProfile>>)(shown => form = shown),
                }));

            var values = (GeneratedFormValues)typeof(SerginGeneratedFormView<ConnectionProfile>)
                .GetField("values", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
            edit(WebUtility.HtmlDecode(page.ToHtmlString()), values);
            await form!.SubmitAsync();
        });

        return Assert.IsType<UpdateConnectionProfileCommand>(Assert.Single(dispatcher.Commands));
    }

    private async Task<Guid> CreateAsync(int limit, string? zone = null)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<CreateConnectionProfileCommandResponse> created = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new CreateConnectionProfileCommand(
                new ConnectionProfileName($"form-{Guid.CreateVersion7()}"), new ClientSap(1), new ClientSystemTitle("SRG00001"),
                new SecurityPolicy(3), new TimeoutSeconds(30), new MaxPduSize(1024), IsDefault: false, limit, zone));
        Assert.False(created.IsError, created.IsError ? created.FirstError.Description : string.Empty);

        return created.Value.Id;
    }

    private async Task<int> StoredLimitAsync(Guid id) => (await StoredAsync(id)).MaxParallelAssociations;

    private async Task<ConnectionProfileQueryResponse> StoredAsync(Guid id)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        ErrorOr<ConnectionProfileQueryResponse> loaded = await scope.ServiceProvider.GetRequiredService<ISerginDispatcher>()
            .SendAsync(new GetConnectionProfileByIdQueryCommand(new ConnectionProfileId(id)));
        Assert.False(loaded.IsError, loaded.IsError ? loaded.FirstError.Description : string.Empty);

        return loaded.Value;
    }

    private sealed class FormServices(IServiceProvider inner, ISerginDispatcher dispatcher) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(ISerginDispatcher) ? dispatcher : inner.GetService(serviceType);
    }

    /// <summary>Keeps the update commands that went through it and succeeded.</summary>
    private sealed class RecordingDispatcher(ISerginDispatcher inner) : ISerginDispatcher
    {
        public List<object> Commands { get; } = [];

        public Task<ErrorOr<TResponse>> SendAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, CancellationToken cancellationToken = default) =>
            inner.SendAsync(request, cancellationToken);

        public async Task<ErrorOr<Versioned<TResponse>>> SendVersionedAsync<TResponse>(
            IRequest<ErrorOr<TResponse>> request, RowVersion? expected = null, CancellationToken cancellationToken = default)
        {
            ErrorOr<Versioned<TResponse>> result = await inner.SendVersionedAsync(request, expected, cancellationToken);

            if (request is UpdateConnectionProfileCommand && !result.IsError)
            {
                Commands.Add(request);
            }

            return result;
        }
    }

    private sealed class FormHost : ComponentBase
    {
        private static readonly SerginViewHost host = new(
            SerginViewHostKind.Embedded, _ => Task.CompletedTask, headerSlot: null, changed: () => Task.CompletedTask);

        [Parameter]
        public Guid Id { get; set; }

        [Parameter]
        public Action<SerginGeneratedFormView<ConnectionProfile>> OnForm { get; set; } = default!;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<CascadingValue<SerginViewHost>>(1);
            builder.AddComponentParameter(2, nameof(CascadingValue<SerginViewHost>.Value), host);
            builder.AddComponentParameter(3, nameof(CascadingValue<SerginViewHost>.ChildContent), (RenderFragment)(content =>
            {
                content.OpenComponent<SerginGeneratedFormView<ConnectionProfile>>(0);
                content.AddComponentParameter(1, nameof(SerginGeneratedFormView<ConnectionProfile>.Id), (Guid?)Id);
                content.AddComponentReferenceCapture(2, form => OnForm((SerginGeneratedFormView<ConnectionProfile>)form));
                content.CloseComponent();
            }));
            builder.CloseComponent();
        }
    }
}
