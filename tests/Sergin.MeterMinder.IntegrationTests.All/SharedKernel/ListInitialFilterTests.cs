using Microsoft.Extensions.Localization;
using Sergin.MeterMinder.IntegrationTests.All.ListFilters.InitialFilterProbes;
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
/// A generated list can open with filters already set (<see cref="InitialListFilter"/>): they are seeded into the filter state
/// before the first load, so they go out with it, and their chips show the given label until the value changes.
/// </summary>
public sealed class ListInitialFilterTests
{
    private static readonly Guid Owner = Guid.CreateVersion7();

    [Fact]
    public void Initial_filters_are_sent_with_the_first_load()
    {
        GeneratedFilterState state = NewState();

        state.Seed([new InitialListFilter("owner", Owner.ToString(), "Alice"), new InitialListFilter("flag", "true", "Yes")]);

        IReadOnlyList<SerginAppliedFilter> applied = state.Build();
        Assert.Equal(2, applied.Count);
        SerginAppliedFilter owner = Assert.Single(applied, filter => filter.Id == "owner");
        Assert.Equal(FilteringType.equals, owner.Mode);
        Assert.Equal(Owner.ToString(), owner.Value);
        SerginAppliedFilter flag = Assert.Single(applied, filter => filter.Id == "flag");
        Assert.Equal(FilteringType.equals, flag.Mode);
        Assert.Equal("true", flag.Value);
    }

    [Fact]
    public void Chip_shows_the_given_label_before_the_panel_opens()
    {
        GeneratedFilterState state = NewState();

        state.Seed([new InitialListFilter("owner", Owner.ToString(), "Alice")]);

        // No panel was opened: no options are loaded and no component captured, yet the chip names the value.
        SerginAppliedFilter owner = Assert.Single(state.Build());
        Assert.Contains("Alice", owner.LabelData, StringComparison.Ordinal);
        Assert.DoesNotContain(Owner.ToString(), owner.LabelData, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Chip_label_is_dropped_when_the_value_changes()
    {
        GeneratedFilterState state = NewState();
        state.Seed([new InitialListFilter("owner", Owner.ToString(), "Alice")]);
        var other = Guid.CreateVersion7();

        await state.SetValueAsync("owner", other);

        SerginAppliedFilter owner = Assert.Single(state.Build());
        Assert.DoesNotContain("Alice", owner.LabelData, StringComparison.Ordinal);
    }

    [Fact]
    public void Removing_the_chip_clears_the_filter()
    {
        GeneratedFilterState state = NewState();
        state.Seed([new InitialListFilter("owner", Owner.ToString(), "Alice"), new InitialListFilter("flag", "true", "Yes")]);

        state.Clear("owner");

        SerginAppliedFilter left = Assert.Single(state.Build());
        Assert.Equal("flag", left.Id);

        state.ClearAll();
        Assert.Empty(state.Build());
    }

    [Fact]
    public void Unknown_field_and_bad_guid_are_ignored()
    {
        GeneratedFilterState state = NewState();

        state.Seed(
        [
            new InitialListFilter("nothing", "x", "X"),
            new InitialListFilter("owner", "not-a-guid", "Bad"),
        ]);

        Assert.Empty(state.Build());
    }

    [Fact]
    public void Without_initial_filters_nothing_changes()
    {
        GeneratedFilterState state = NewState();

        Assert.Empty(state.Build());

        state.Seed([]);
        Assert.Empty(state.Build());

        state.SetText("flag", "true");
        SerginAppliedFilter flag = Assert.Single(state.Build());
        Assert.Equal("true", flag.Value);
    }

    private static GeneratedFilterState NewState()
    {
        Type[] aggregates = [typeof(InitialFilterProbeAggregateFeatureConfiguration)];
        AggregateViewModel model = AggregateViewRegistry.Build(
            [AggregateViewSource.FromTypes("tst", typeof(InitialFilterProbeViewConfiguration))],
            CommandConfigurationRegistry.FromConfigurationTypes([.. aggregates, typeof(ListInitialFilterProbesQuery)]),
            AggregateFeatureRegistry.FromConfigurationTypes(aggregates),
            TextCatalog.FromSources(
            [
                TextSource.Common,
                TextSource.FromTypes("Tst", TextOrigin.Ui, typeof(InitialFilterProbeTexts)),
            ])).For<InitialFilterProbe>();

        return new GeneratedFilterState(model, new GeneratedFilterServices(null!, null!, new EchoLocalizer(), null!, null!));
    }

    private sealed class EchoLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] =>
            new(name, name, resourceNotFound: true);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
