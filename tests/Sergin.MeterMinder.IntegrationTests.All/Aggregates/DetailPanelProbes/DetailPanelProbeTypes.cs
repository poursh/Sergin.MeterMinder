using Microsoft.AspNetCore.Components;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;

// Probe views and panel configurations for the detail panel registry tests. Their own namespace, so no host scans them;
// a test feeds them to AggregateViewTestRegistry.Build / BuildWith by name. They borrow the PlainProbe and ChildHost roots.

internal sealed class ProbePanelA : ComponentBase;

internal sealed class ProbePanelB : ComponentBase;

internal sealed class ProbeSection : ComponentBase
{
    [Parameter]
    public AggregateViewContext Context { get; set; } = default!;
}

/// <summary>A plain root with a panel key.</summary>
internal sealed class KeyedPlainProbeViewConfiguration : IAggregateViewConfiguration<PlainProbe>
{
    public void Configure(AggregateViewBuilder<PlainProbe> view) =>
        view.Title(PlainProbeTexts.Title)
            .Routes("/tst/plain-probes", id => $"/tst/plain-probes/{id}", edit: id => $"/tst/plain-probes/{id}/edit")
            .PanelKey("probe.plain");
}

/// <summary>A plain root declaring the key two views must not share.</summary>
internal sealed class DuplicateKeyPlainProbeViewConfiguration : IAggregateViewConfiguration<PlainProbe>
{
    public void Configure(AggregateViewBuilder<PlainProbe> view) =>
        view.Title(PlainProbeTexts.Title)
            .Routes("/tst/plain-probes", id => $"/tst/plain-probes/{id}", edit: id => $"/tst/plain-probes/{id}/edit")
            .PanelKey("probe.dup");
}

/// <summary>A child drawn by its own section, with a panel key.</summary>
internal sealed class KeyedChildHostViewConfiguration : IAggregateViewConfiguration<ChildHost>
{
    public void Configure(AggregateViewBuilder<ChildHost> view) =>
        view.Child<ViewProbeChild>(child => child.Named(ViewProbeChildTexts.Singular).Section<ProbeSection>().PanelKey("probe.child"));
}

/// <summary>A child declaring the same key as <see cref="DuplicateKeyPlainProbeViewConfiguration"/>.</summary>
internal sealed class DuplicateKeyChildHostViewConfiguration : IAggregateViewConfiguration<ChildHost>
{
    public void Configure(AggregateViewBuilder<ChildHost> view) =>
        view.Child<ViewProbeChild>(child => child.Named(ViewProbeChildTexts.Singular).Section<ProbeSection>().PanelKey("probe.dup"));
}

/// <summary>Panels added out of order: B (200) before A (100).</summary>
internal sealed class PlainPanelConfiguration : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels) =>
        panels.For("probe.plain").Add<ProbePanelB>(order: 200).Add<ProbePanelA>(order: 100);
}

/// <summary>A panel for a key no view declares.</summary>
internal sealed class MissingKeyPanelConfiguration : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels) => panels.For("probe.missing").Add<ProbePanelA>();
}

/// <summary>One class that is both a view configuration and a panel configuration, for the same key.</summary>
internal sealed class ViewAndPanelConfiguration : IAggregateViewConfiguration<PlainProbe>, IDetailPanelConfiguration
{
    public void Configure(AggregateViewBuilder<PlainProbe> view) =>
        view.Title(PlainProbeTexts.Title)
            .Routes("/tst/plain-probes", id => $"/tst/plain-probes/{id}", edit: id => $"/tst/plain-probes/{id}/edit")
            .PanelKey("probe.both");

    public void Configure(DetailPanelBuilder panels) => panels.For("probe.both").Add<ProbePanelA>();
}

/// <summary>The same component added twice under one key.</summary>
internal sealed class TwicePanelConfiguration : IDetailPanelConfiguration
{
    public void Configure(DetailPanelBuilder panels) => panels.For("probe.plain").Add<ProbePanelA>(order: 100).Add<ProbePanelA>(order: 200);
}
