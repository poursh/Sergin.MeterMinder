using Sergin.MeterMinder.IntegrationTests.All.Aggregates.DetailPanelProbes;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;

namespace Sergin.MeterMinder.IntegrationTests.All.Aggregates;

/// <summary>What the view registry does with panel keys on views and panel configurations that add components under them.</summary>
public sealed class DetailPanelRegistryTests
{
    [Fact]
    public void PanelsFor_returns_declared_panels_in_order()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(KeyedPlainProbeViewConfiguration), typeof(PlainPanelConfiguration));

        Assert.Equal([typeof(ProbePanelA), typeof(ProbePanelB)], registry.PanelsFor("probe.plain").Select(panel => panel.Component));
        Assert.All(registry.PanelsFor("probe.plain"), panel => Assert.Equal(typeof(PlainPanelConfiguration), panel.Configuration));
        Assert.Equal("probe.plain", registry.For<PlainProbe>().PanelKey);
    }

    [Fact]
    public void Child_view_carries_its_panel_key()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(KeyedChildHostViewConfiguration));

        Assert.Equal("probe.child", registry.Find(typeof(ChildHost))!.Children.Single().PanelKey);
    }

    [Fact]
    public void Panel_for_undeclared_key_refuses_build()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => AggregateViewTestRegistry.Build(typeof(KeyedPlainProbeViewConfiguration), typeof(MissingKeyPanelConfiguration)));

        Assert.Contains("probe.missing", exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(MissingKeyPanelConfiguration), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Same_key_on_two_views_refuses_build()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => AggregateViewTestRegistry.Build(typeof(DuplicateKeyPlainProbeViewConfiguration), typeof(DuplicateKeyChildHostViewConfiguration)));

        Assert.Contains("probe.dup", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void PanelsFor_unknown_or_null_key_is_empty()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(KeyedPlainProbeViewConfiguration), typeof(PlainPanelConfiguration));

        Assert.Empty(registry.PanelsFor("probe.unknown"));
        Assert.Empty(registry.PanelsFor(null));
    }

    [Fact]
    public void Class_that_is_view_and_panel_configuration_keeps_both()
    {
        AggregateViewRegistry registry = AggregateViewTestRegistry.Build(typeof(ViewAndPanelConfiguration));

        Assert.Equal("probe.both", registry.For<PlainProbe>().PanelKey);
        Assert.Equal([typeof(ProbePanelA)], registry.PanelsFor("probe.both").Select(panel => panel.Component));
    }

    [Fact]
    public void Same_component_twice_under_one_key_refuses_build()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => AggregateViewTestRegistry.Build(typeof(KeyedPlainProbeViewConfiguration), typeof(TwicePanelConfiguration)));

        Assert.Contains(nameof(ProbePanelA), exception.Message, StringComparison.Ordinal);
        Assert.Contains("probe.plain", exception.Message, StringComparison.Ordinal);
        Assert.Contains("more than once", exception.Message, StringComparison.Ordinal);
    }
}
