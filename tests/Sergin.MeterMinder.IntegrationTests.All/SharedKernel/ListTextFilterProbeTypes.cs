using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

// Two namespaces, one list field set each: a list query's field set is the one declared beside it. Both probes declare the
// same "mismatch" Text field; the second one leaves out the equals mode.

namespace Sergin.MeterMinder.IntegrationTests.All.ListFilters.TextFilterProbes
{
    internal sealed record TextFilterProbeId(Guid Value);

    internal sealed class TextFilterProbe : AggregateRoot<TextFilterProbeId>;

    public static class TextFilterProbeTexts
    {
        public static TextCategory Category { get; } = TextCategory.Create("Tst", "TextFilterProbes");

        public static TextDefinition Singular { get; } = Category.Text("Singular", "Text filter probe");

        public static FieldText Mismatch { get; } = Category.Field(nameof(Mismatch), "Mismatch");
    }

    internal sealed class TextFilterProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<TextFilterProbe>
    {
        public void Configure(AggregateFeatureBuilder<TextFilterProbe> builder) =>
            builder.Texts(TextFilterProbeTexts.Category).Named(TextFilterProbeTexts.Singular);
    }

    internal sealed record TextFilterProbeListItem(Guid Id);

    internal sealed record ListTextFilterProbesQuery : ListQuery<TextFilterProbeListItem>, IListOf<TextFilterProbe>
    {
        public ListTextFilterProbesQuery(Paggination paggination)
            : base(paggination)
        {
        }
    }

    public static class TextFilterProbeListFields
    {
        public static ListFieldSet Set { get; } =
            ListFieldSet.Create(ListField.FilterOnly("mismatch", ListFieldKind.Text, FilteringType.equals));
    }

    /// <summary>The component a Text filter is given: <c>string? Value</c>, <c>EventCallback&lt;string?&gt; ValueChanged</c>.</summary>
    public sealed class TextFilterProbeComponent : Microsoft.AspNetCore.Components.ComponentBase
    {
        [Microsoft.AspNetCore.Components.Parameter]
        public string? Value { get; set; }

        [Microsoft.AspNetCore.Components.Parameter]
        public Microsoft.AspNetCore.Components.EventCallback<string?> ValueChanged { get; set; }
    }

    internal sealed class TextFilterProbeViewConfiguration : IAggregateViewConfiguration<TextFilterProbe>
    {
        public void Configure(AggregateViewBuilder<TextFilterProbe> view) =>
            view.List<TextFilterProbeListItem>(list => list.Filter("mismatch", typeof(TextFilterProbeComponent)));
    }
}

namespace Sergin.MeterMinder.IntegrationTests.All.ListFilters.TextFilterNoEqualsProbes
{
    internal sealed record NoEqualsProbeId(Guid Value);

    internal sealed class NoEqualsProbe : AggregateRoot<NoEqualsProbeId>;

    public static class NoEqualsProbeTexts
    {
        public static TextCategory Category { get; } = TextCategory.Create("Tst", "NoEqualsProbes");

        public static TextDefinition Singular { get; } = Category.Text("Singular", "No equals probe");
    }

    internal sealed class NoEqualsProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<NoEqualsProbe>
    {
        public void Configure(AggregateFeatureBuilder<NoEqualsProbe> builder) =>
            builder.Texts(NoEqualsProbeTexts.Category).Named(NoEqualsProbeTexts.Singular);
    }

    internal sealed record NoEqualsProbeListItem(Guid Id);

    internal sealed record ListNoEqualsProbesQuery : ListQuery<NoEqualsProbeListItem>, IListOf<NoEqualsProbe>
    {
        public ListNoEqualsProbesQuery(Paggination paggination)
            : base(paggination)
        {
        }
    }

    public static class NoEqualsProbeListFields
    {
        public static ListFieldSet Set { get; } =
            ListFieldSet.Create(ListField.FilterOnly("mismatch", ListFieldKind.Text, FilteringType.contains));
    }

    internal sealed class NoEqualsProbeViewConfiguration : IAggregateViewConfiguration<NoEqualsProbe>
    {
        public void Configure(AggregateViewBuilder<NoEqualsProbe> view) =>
            view.List<NoEqualsProbeListItem>(list => list.Filter("mismatch", typeof(TextFilterProbes.TextFilterProbeComponent)));
    }
}
