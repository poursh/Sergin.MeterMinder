using Microsoft.Extensions.Localization;
using Sergin.MeterMinder.IntegrationTests.All.ListFilters.TextFilterNoEqualsProbes;
using Sergin.MeterMinder.IntegrationTests.All.ListFilters.TextFilterProbes;
using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Model;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Views.Parts;
using Sergin.SharedKernel.Presentation.Blazor.Lists;

namespace Sergin.MeterMinder.IntegrationTests.All.ListFilters;

/// <summary>
/// A list's Text field with the equals mode can be filtered through a component the view configuration gives
/// (<c>Filter(id, component)</c>): the filter is offered and its value goes out as text with equals. A Text field with no
/// equals mode, given a component, is refused at start.
/// </summary>
public sealed class ListTextFilterTests
{
    [Fact]
    public void Text_filter_with_component_is_offered_and_sent_as_equals()
    {
        AggregateViewModel model = Build(typeof(TextFilterProbeViewConfiguration)).For<TextFilterProbe>();

        ListFilterView filter = Assert.Single(model.ListFilters);
        Assert.Equal("mismatch", filter.Field.Id);
        Assert.Equal(typeof(TextFilterProbeComponent), filter.Component);

        var state = new GeneratedFilterState(model, new GeneratedFilterServices(null!, null!, new EchoLocalizer(), null!, null!));
        GeneratedFilterEntry entry = Assert.Single(state.Entries);
        Assert.Equal("mismatch", entry.Field.Id);
        Assert.Empty(state.Build());

        state.SetText("mismatch", "true");

        SerginAppliedFilter applied = Assert.Single(state.Build());
        Assert.Equal("mismatch", applied.Id);
        Assert.Equal(FilteringType.equals, applied.Mode);
        Assert.Equal("true", applied.Value);

        state.Clear("mismatch");
        Assert.Empty(state.Build());
    }

    [Fact]
    public void Text_filter_without_equals_is_refused_at_start()
    {
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(
            () => Build(typeof(NoEqualsProbeViewConfiguration)));

        Assert.Contains(nameof(NoEqualsProbeViewConfiguration), refused.Message, StringComparison.Ordinal);
        Assert.Contains("mismatch", refused.Message, StringComparison.Ordinal);
    }

    private static AggregateViewRegistry Build(Type viewConfiguration)
    {
        Type[] aggregates = [typeof(TextFilterProbeAggregateFeatureConfiguration), typeof(NoEqualsProbeAggregateFeatureConfiguration)];

        return AggregateViewRegistry.Build(
            [AggregateViewSource.FromTypes("tst", viewConfiguration)],
            CommandConfigurationRegistry.FromConfigurationTypes([.. aggregates, typeof(ListTextFilterProbesQuery), typeof(ListNoEqualsProbesQuery)]),
            AggregateFeatureRegistry.FromConfigurationTypes(aggregates),
            TextCatalog.FromSources(
            [
                TextSource.Common,
                TextSource.FromTypes("Tst", TextOrigin.Ui, typeof(TextFilterProbeTexts), typeof(NoEqualsProbeTexts)),
            ]));
    }

    private sealed class EchoLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, name);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
