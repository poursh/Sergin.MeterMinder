using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Commands.Queries;
using Sergin.SharedKernel.Application.Commands.Types;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Domain;
using Sergin.SharedKernel.Presentation.Blazor.Aggregates.Configuration;

// One list with an Identifier field (through a component) and a Text field (through a component), for the initial filters.

namespace Sergin.MeterMinder.IntegrationTests.All.ListFilters.InitialFilterProbes;

internal sealed record InitialFilterProbeId(Guid Value);

internal sealed class InitialFilterProbe : AggregateRoot<InitialFilterProbeId>;

public static class InitialFilterProbeTexts
{
    public static TextCategory Category { get; } = TextCategory.Create("Tst", "InitialFilterProbes");

    public static TextDefinition Singular { get; } = Category.Text("Singular", "Initial filter probe");

    public static FieldText Owner { get; } = Category.Field(nameof(Owner), "Owner");

    public static FieldText Flag { get; } = Category.Field(nameof(Flag), "Flag");
}

internal sealed class InitialFilterProbeAggregateFeatureConfiguration : IAggregateFeatureConfiguration<InitialFilterProbe>
{
    public void Configure(AggregateFeatureBuilder<InitialFilterProbe> builder) =>
        builder.Texts(InitialFilterProbeTexts.Category).Named(InitialFilterProbeTexts.Singular);
}

internal sealed record InitialFilterProbeListItem(Guid Id);

internal sealed record ListInitialFilterProbesQuery : ListQuery<InitialFilterProbeListItem>, IListOf<InitialFilterProbe>
{
    public ListInitialFilterProbesQuery(Paggination paggination)
        : base(paggination)
    {
    }
}

public static class InitialFilterProbeListFields
{
    public static ListFieldSet Set { get; } = ListFieldSet.Create(
        ListField.FilterOnly("owner", ListFieldKind.Identifier, FilteringType.equals),
        ListField.FilterOnly("flag", ListFieldKind.Text, FilteringType.equals));
}

public sealed class InitialFilterOwnerComponent : Microsoft.AspNetCore.Components.ComponentBase
{
    [Microsoft.AspNetCore.Components.Parameter]
    public Guid? Value { get; set; }

    [Microsoft.AspNetCore.Components.Parameter]
    public Microsoft.AspNetCore.Components.EventCallback<Guid?> ValueChanged { get; set; }
}

public sealed class InitialFilterFlagComponent : Microsoft.AspNetCore.Components.ComponentBase
{
    [Microsoft.AspNetCore.Components.Parameter]
    public string? Value { get; set; }

    [Microsoft.AspNetCore.Components.Parameter]
    public Microsoft.AspNetCore.Components.EventCallback<string?> ValueChanged { get; set; }
}

internal sealed class InitialFilterProbeViewConfiguration : IAggregateViewConfiguration<InitialFilterProbe>
{
    public void Configure(AggregateViewBuilder<InitialFilterProbe> view) =>
        view.List<InitialFilterProbeListItem>(list =>
        {
            list.Filter("owner", typeof(InitialFilterOwnerComponent));
            list.Filter("flag", typeof(InitialFilterFlagComponent));
        });
}
