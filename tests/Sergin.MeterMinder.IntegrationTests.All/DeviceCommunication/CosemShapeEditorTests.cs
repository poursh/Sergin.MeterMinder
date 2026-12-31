#pragma warning disable BL0006 // A test renderer has to read the render tree.
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.Cosem;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.MeterMinder.DeviceCommunication.Presentation.Blazor.DeviceProfiles.Cosem;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The editor of a value with a shape: what it draws, and the JSON it makes of what is typed, which the writer then takes.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class CosemShapeEditorTests(SerginWebApiFactory<Program> factory)
{
    private const string Key = "000102030405060708090A0B0C0D0E0F";

    private static readonly CosemScalar secretKey = new("octet-string", CosemTextForm.Hex, 16, 16, Secret: true);

    private static readonly CosemList meters = new(new CosemStructure(
    [
        new("number", "meter.number", new CosemScalar("octet-string", MinLength: 1, MaxLength: 32)),
        new("signIn", "meter.sign-in", new CosemScalar("enum", Choices: [new(0, "none"), new(1, "lls"), new(2, "hls")])),
        new("secret", "meter.secret", new CosemDependent("signIn", new Dictionary<long, CosemShape>
        {
            [0] = new CosemEmptyArray(),
            [1] = new CosemScalar("octet-string", MinLength: 1, MaxLength: 32, Secret: true),
            [2] = new CosemKeyed([new(0, "ek", secretKey, true), new(2, "ak", secretKey, true), new(1, "gk", secretKey, true), new(3, "mk", secretKey, false)]),
        })),
    ]));

    [Fact]
    public async Task A_number_with_names_is_a_select()
    {
        await using LiveEditor editor = await OpenAsync(new CosemScalar("enum", Choices: [new(10, "plc"), new(11, "rf")]));

        await editor.ChooseAsync("value", "11");

        Assert.Equal("\"11\"", editor.Json);
        Assert.False(editor.Written.IsError);
    }

    [Fact]
    public async Task A_list_adds_and_removes_rows()
    {
        await using LiveEditor editor = await OpenAsync(meters);

        await editor.TypeAsync("value[0].number", "17");
        await editor.ClickAsync("value:add");
        await editor.TypeAsync("value[1].number", "18");
        await editor.ChooseAsync("value[1].signIn", "0");
        await editor.ClickAsync("value[0]:remove");

        Assert.Equal("""[{"number":"18","signIn":"0"}]""", editor.Json);
        Assert.False(editor.Written.IsError);
        Assert.Contains("meter.number", await editor.HtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_changed_sign_in_changes_the_secret_fields_and_drops_the_secret()
    {
        await using LiveEditor editor = await OpenAsync(meters);
        await editor.TypeAsync("value[0].number", "17");
        await editor.ChooseAsync("value[0].signIn", "1");
        await editor.TypeAsync("value[0].secret", "S3cret");
        Assert.False(editor.Written.IsError);

        await editor.ChooseAsync("value[0].signIn", "2");

        string html = await editor.HtmlAsync();
        Assert.DoesNotContain("S3cret", editor.Json, StringComparison.Ordinal);
        Assert.DoesNotContain("S3cret", html, StringComparison.Ordinal);
        Assert.Equal(4, html.Split("type=\"password\"").Length - 1);
        foreach (int id in new[] { 0, 1, 2 })
        {
            Assert.True(editor.Written.IsError);
            await editor.TypeAsync($"value[0].secret.{id}", Key);
        }

        Assert.False(editor.Written.IsError);

        // An optional one that is emptied again is left out, not sent empty.
        await editor.TypeAsync("value[0].secret.3", Key);
        await editor.TypeAsync("value[0].secret.3", string.Empty);
        Assert.False(editor.Written.IsError);
        Assert.DoesNotContain("\"3\"", editor.Json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_of_texts_is_one_text_area()
    {
        await using LiveEditor editor = await OpenAsync(new CosemList(new CosemScalar("octet-string", MinLength: 1, MaxLength: 4)));

        await editor.TypeAsync("value", " 17 \r\n\n18\n");

        Assert.Equal("""["17","18"]""", editor.Json);
        Assert.Contains("<textarea", await editor.HtmlAsync(), StringComparison.Ordinal);

        await editor.TypeAsync("value", "17\n\n18900");
        Assert.Contains("Line 3 is not valid.", await editor.HtmlAsync(), StringComparison.Ordinal);
        await editor.TypeAsync("value", "\n");
        Assert.True(editor.Written.IsError);
    }

    [Fact]
    public async Task A_text_out_of_its_limits_says_what_they_are()
    {
        await using LiveEditor editor = await OpenAsync(new CosemScalar("long-unsigned", Min: 1, Max: 65535));

        Assert.DoesNotContain("mud-input-error", await editor.HtmlAsync(), StringComparison.Ordinal);
        await editor.TypeAsync("value", "0");

        string html = await editor.HtmlAsync();
        Assert.Contains("mud-input-error", html, StringComparison.Ordinal);
        Assert.Contains("A number from 1 to 65535.", html, StringComparison.Ordinal);
    }

    // Nothing typed is not an empty text: that would clear the setting.
    [Fact]
    public async Task An_untouched_text_is_no_value()
    {
        await using LiveEditor editor = await OpenAsync(new CosemScalar("visible-string", MaxLength: 48));

        Assert.True(editor.Written.IsError);
        await editor.TypeAsync("value", "cmnet");
        await editor.TypeAsync("value", string.Empty);
        Assert.False(editor.Written.IsError);
    }

    private Task<LiveEditor> OpenAsync(CosemShape shape) => LiveEditor.OpenAsync(factory.Services, shape);

    private sealed class Host : ComponentBase
    {
        [Parameter]
        public CosemShape Shape { get; set; } = default!;

        public JsonNode? Value { get; private set; }

        protected override void OnInitialized() => Value = CosemShapeEditor.Start(Shape);

        protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
        {
            builder.OpenComponent<CosemShapeEditor>(0);
            builder.AddComponentParameter(1, nameof(CosemShapeEditor.Shape), Shape);
            builder.AddComponentParameter(2, nameof(CosemShapeEditor.Value), Value);
            builder.AddComponentParameter(3, nameof(CosemShapeEditor.ValueChanged), EventCallback.Factory.Create<JsonNode?>(this, value => Value = value));
            builder.AddComponentParameter(4, nameof(CosemShapeEditor.Errors), CosemShapeEditor.ErrorsOf(Shape, Value));
            builder.CloseComponent();
        }
    }

    private sealed class LiveEditor : LiveRenderer, IAsyncDisposable
    {
        private readonly AsyncServiceScope scope;
        private readonly Dictionary<string, ulong> clicks = [];
        private readonly Dictionary<string, ulong> inputs = [];
        private readonly CosemShape shape;
        private Host host = default!;
        private int root;

        private LiveEditor(AsyncServiceScope scope, CosemShape shape)
            : base(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<ILoggerFactory>())
        {
            this.scope = scope;
            this.shape = shape;
        }

        public string Json => host.Value?.ToJsonString() ?? "null";

        public ErrorOr.ErrorOr<string> Written => CosemShapeWriter.ToXml(shape, host.Value);

        public static async Task<LiveEditor> OpenAsync(IServiceProvider services, CosemShape shape)
        {
            var editor = new LiveEditor(services.CreateAsyncScope(), shape);
            await editor.Dispatcher.InvokeAsync(() =>
            {
                editor.host = (Host)editor.InstantiateComponent(typeof(Host));
                editor.root = editor.AssignRootComponentId(editor.host);

                return editor.RenderRootComponentAsync(editor.root, ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Host.Shape)] = shape }));
            });

            return editor;
        }

        public Task<string> HtmlAsync() => Dispatcher.InvokeAsync(() =>
        {
            Assert.Empty(Errors);
            clicks.Clear();
            inputs.Clear();
            var html = new StringBuilder();
            Write(html, root, clicks, inputs);

            return WebUtility.HtmlDecode(html.ToString());
        });

        public async Task TypeAsync(string field, string text)
        {
            await HtmlAsync();
            await Dispatcher.InvokeAsync(() => DispatchEventAsync(inputs[field], null, new ChangeEventArgs { Value = text }));
        }

        public async Task ChooseAsync(string field, string value)
        {
            await HtmlAsync();
            await Dispatcher.InvokeAsync(() => Selects[field].ValueChanged.InvokeAsync(value));
        }

        public async Task ClickAsync(string command)
        {
            await HtmlAsync();
            await Dispatcher.InvokeAsync(() => DispatchEventAsync(clicks[command], null, new MouseEventArgs()));
        }

        public new async ValueTask DisposeAsync()
        {
            await Dispatcher.InvokeAsync(() => base.DisposeAsync().AsTask());
            await scope.DisposeAsync();
        }
    }
}
