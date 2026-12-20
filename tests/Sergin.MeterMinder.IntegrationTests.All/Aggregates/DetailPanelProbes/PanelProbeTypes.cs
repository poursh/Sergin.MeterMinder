using System.Collections.Concurrent;
using ErrorOr;
using MediatR;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;

// A test-only root with a child entity, both declaring a panel key: the generated detail views of each render the panels the
// configurations below add. Only PanelProbeTestHost registers them, into a test host; nothing reaches a database.

internal sealed record PanelRootId(Guid Value);

internal sealed class PanelRoot : AggregateRoot<PanelRootId>;

internal sealed record PanelChildId(Guid Value);

internal sealed class PanelChild : Entity<PanelChildId>;

public static class PanelRootTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "PanelRoots");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Panel root");

    public static TextDefinition Title { get; } = Category.Text("Title", "Panel roots");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");
}

public static class PanelChildTexts
{
    public static TextCategory Category { get; } = PanelRootTexts.Category.Child("Children");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Panel child");

    public static FieldText Name { get; } = Category.Field(nameof(Name), "Name");
}

internal static class PanelProbeRoutes
{
    public static string Detail(Guid id) => $"/tst/panel-roots/{id}";

    public static string ChildDetail(Guid rootId, Guid id) => $"/tst/panel-roots/{rootId}/children/{id}";
}

internal sealed class PanelRootAggregateFeatureConfiguration : IAggregateFeatureConfiguration<PanelRoot>
{
    public void Configure(AggregateFeatureBuilder<PanelRoot> builder) =>
        builder.Texts(PanelRootTexts.Category).Named(PanelRootTexts.Singular);
}

internal sealed record PanelRootResponse(Guid Id, string Name);

internal sealed record GetPanelRootQuery(PanelRootId Id) : IQuery<PanelRootResponse>, IGetOneQuery<PanelRoot, PanelRootId>;

internal sealed record PanelChildResponse(Guid Id, string Name);

internal sealed record GetPanelChildQuery(PanelRootId RootId, PanelChildId Id)
    : IQuery<PanelChildResponse>, IChildGetOneQuery<PanelRoot, PanelRootId, PanelChild, PanelChildId>;

internal sealed class GetPanelChildQueryConfiguration : ICommandConfiguration<GetPanelChildQuery>
{
    public void Configure(CommandConfigurationBuilder<GetPanelChildQuery> builder) => builder.Texts(PanelChildTexts.Category);
}

internal sealed class PanelRootViewConfiguration : IAggregateViewConfiguration<PanelRoot>
{
    public void Configure(AggregateViewBuilder<PanelRoot> view)
    {
        view.Title(PanelRootTexts.Title).Routes(detail: PanelProbeRoutes.Detail).PanelKey("probe.panel-root");
        view.Child<PanelChild>(child => child.Named(PanelChildTexts.Singular).Routes(detail: PanelProbeRoutes.ChildDetail).PanelKey("probe.panel-child"));
    }
}

/// <summary>Whether <see cref="FailingPanel"/> throws; one per test host, so a test turns it on for its own page only.</summary>
internal sealed class PanelProbeSwitch
{
    public bool Fail { get; set; }
}

/// <summary>Prints the record id the panel was given.</summary>
internal sealed class RootIdPanel : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public SerginDetailPanelContext Context { get; set; } = default!;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
        builder.AddContent(0, $"panel:{Context.RecordId}");
}

/// <summary>Prints the child's id and its root's id.</summary>
internal sealed class ChildIdPanel : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public SerginDetailPanelContext Context { get; set; } = default!;

    protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder) =>
        builder.AddContent(0, $"child:{Context.RecordId}:{Context.ParentId}");
}

/// <summary>Throws while the switch is on.</summary>
internal sealed class FailingPanel : ComponentBase
{
    [Parameter]
    [EditorRequired]
    public SerginDetailPanelContext Context { get; set; } = default!;

    [Inject]
    private PanelProbeSwitch Switch { get; set; } = default!;

    protected override void OnParametersSet()
    {
        if (Switch.Fail)
        {
            throw new InvalidOperationException("The probe panel failed.");
        }
    }
}

internal sealed class PanelProbePanelConfiguration : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels)
    {
        panels.For("probe.panel-root").Add<RootIdPanel>(order: 100).Add<FailingPanel>(order: 200);
        panels.For("probe.panel-child").Add<ChildIdPanel>(order: 100).Add<FailingPanel>(order: 200);
    }
}

internal sealed class PanelProbeStore
{
    private readonly ConcurrentDictionary<Guid, string> roots = new();
    private readonly ConcurrentDictionary<Guid, (Guid RootId, string Name)> children = new();

    public Guid AddRoot(string name)
    {
        var id = Guid.CreateVersion7();
        roots[id] = name;

        return id;
    }

    public Guid AddChild(Guid rootId, string name)
    {
        var id = Guid.CreateVersion7();
        children[id] = (rootId, name);

        return id;
    }

    public int Loads { get; set; }

    public PanelRootResponse? FindRoot(Guid id) => roots.TryGetValue(id, out string? name) ? new PanelRootResponse(id, name) : null;

    public PanelChildResponse? FindChild(Guid rootId, Guid id) =>
        children.TryGetValue(id, out (Guid RootId, string Name) found) && found.RootId == rootId ? new PanelChildResponse(id, found.Name) : null;
}

internal sealed class GetPanelRootQueryHandler(PanelProbeStore store) : IRequestHandler<GetPanelRootQuery, ErrorOr<PanelRootResponse>>
{
    public Task<ErrorOr<PanelRootResponse>> Handle(GetPanelRootQuery request, CancellationToken cancellationToken) =>
        Task.FromResult<ErrorOr<PanelRootResponse>>(store.FindRoot(request.Id.Value) is { } found ? found : Error.NotFound());
}

internal sealed class GetPanelChildQueryHandler(PanelProbeStore store) : IRequestHandler<GetPanelChildQuery, ErrorOr<PanelChildResponse>>
{
    public Task<ErrorOr<PanelChildResponse>> Handle(GetPanelChildQuery request, CancellationToken cancellationToken)
    {
        store.Loads++;

        return Task.FromResult<ErrorOr<PanelChildResponse>>(store.FindChild(request.RootId.Value, request.Id.Value) is { } found ? found : Error.NotFound());
    }
}

/// <summary>Puts the panel probe into a test host (call after <see cref="ViewProbeTestHost.AddTo"/>): requests, texts, views, panels and handlers.</summary>
internal static class PanelProbeTestHost
{
    public static void AddTo(IServiceCollection services)
    {
        services.AddSingleton(ModuleConfigurationSource.FromTypes(
            typeof(PanelRootAggregateFeatureConfiguration),
            typeof(GetPanelRootQuery),
            typeof(GetPanelChildQuery),
            typeof(GetPanelChildQueryConfiguration)));
        services.AddSingleton(TextSource.FromTypes("Tst", TextOrigin.Ui, typeof(PanelRootTexts), typeof(PanelChildTexts)));
        services.AddSingleton(AggregateViewSource.FromTypes("tst", typeof(PanelRootViewConfiguration), typeof(PanelProbePanelConfiguration)));

        services.AddSingleton<PanelProbeStore>();
        services.AddSingleton<PanelProbeSwitch>();
        services.AddTransient<IRequestHandler<GetPanelRootQuery, ErrorOr<PanelRootResponse>>, GetPanelRootQueryHandler>();
        services.AddTransient<IRequestHandler<GetPanelChildQuery, ErrorOr<PanelChildResponse>>, GetPanelChildQueryHandler>();
    }
}
