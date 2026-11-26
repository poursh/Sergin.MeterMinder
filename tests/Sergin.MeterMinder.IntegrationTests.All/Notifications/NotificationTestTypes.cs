using Sergin.SharedKernel.Application.Aggregates;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.Domain;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

internal sealed class ProbeRoot : AggregateRoot<Guid>;

internal sealed class OtherProbeRoot : AggregateRoot<Guid>;

internal static class ProbeTexts
{
    private static readonly TextCategory category = TextCategory.Create("Probe", "ProbeRoot");

    public static TextDefinition HappenedTitle { get; } = category.Text("HappenedTitle", "Something happened");

    public static TextDefinition HappenedBody { get; } = category.Text("HappenedBody", "It happened to {Name}.");
}

internal static class ProbeKinds
{
    public static NotificationKind Happened { get; } =
        NotificationKind.Create("pr.probe-root.happened", ProbeTexts.HappenedTitle, ProbeTexts.HappenedBody, NotificationImportance.Important);

    public static NotificationKind OtherSchema { get; } =
        NotificationKind.Create("dm.probe-root.happened", ProbeTexts.HappenedTitle);

    public static NotificationKind Sys { get; } =
        NotificationKind.Create("sys.probe.happened", ProbeTexts.HappenedTitle);
}

internal sealed class ProbeRootConfiguration : IAggregateFeatureConfiguration<ProbeRoot>
{
    public void Configure(AggregateFeatureBuilder<ProbeRoot> builder) =>
        builder.Notifications(ProbeKinds.Happened, ProbeKinds.Happened);
}

internal sealed class OtherProbeRootConfiguration : IAggregateFeatureConfiguration<OtherProbeRoot>
{
    public void Configure(AggregateFeatureBuilder<OtherProbeRoot> builder) =>
        builder.Notifications(ProbeKinds.Happened);
}

internal sealed class OtherSchemaProbeRootConfiguration : IAggregateFeatureConfiguration<ProbeRoot>
{
    public void Configure(AggregateFeatureBuilder<ProbeRoot> builder) =>
        builder.Notifications(ProbeKinds.OtherSchema);
}

internal sealed class SysProbeRootConfiguration : IAggregateFeatureConfiguration<ProbeRoot>
{
    public void Configure(AggregateFeatureBuilder<ProbeRoot> builder) =>
        builder.Notifications(ProbeKinds.Sys);
}
