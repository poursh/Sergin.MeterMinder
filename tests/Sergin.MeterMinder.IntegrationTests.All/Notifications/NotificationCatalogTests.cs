using Microsoft.Extensions.DependencyInjection;
using Sergin.SharedKernel.Application.Commands.Configuration;
using Sergin.SharedKernel.Application.Notifications;
using Sergin.SharedKernel.Domain.Notifications;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.Notifications;

[Collection(nameof(IntegrationTestCollection))]
public sealed class NotificationCatalogTests(SerginWebApiFactory<Program> factory)
{
    private static NotificationCatalog Build(params Type[] configurations) =>
        NotificationCatalog.FromSources([ModuleConfigurationSource.FromTypes(configurations)]);

    [Fact]
    public void Catalog_HoldsWhatAConfigurationDeclares()
    {
        NotificationCatalog catalog = Build(typeof(ProbeRootConfiguration));

        Assert.True(catalog.TryGet("pr.probe-root.happened", out NotificationKind? kind));
        Assert.Equal(ProbeTexts.HappenedTitle, kind.Title);
        Assert.Equal(ProbeTexts.HappenedBody, kind.Body);
        Assert.Equal(NotificationImportance.Important, kind.Importance);
        Assert.Equal("pr", kind.Schema);
        Assert.Single(catalog.Kinds);
        Assert.False(catalog.TryGet("pr.probe-root.other", out _));
    }

    [Fact]
    public void Catalog_RefusesSameNameFromTwoRoots()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() =>
            Build(typeof(ProbeRootConfiguration), typeof(OtherProbeRootConfiguration)));

        Assert.Contains("pr.probe-root.happened", exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(ProbeRoot), exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(OtherProbeRoot), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_RefusesNameOutsideModuleSchema()
    {
        var source = ModuleConfigurationSource.FromTypesInSchema("pr", typeof(OtherSchemaProbeRootConfiguration));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => NotificationCatalog.FromSources([source]));

        Assert.Contains("dm.probe-root.happened", exception.Message, StringComparison.Ordinal);
        Assert.Contains("pr", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Catalog_RefusesSysFromAModule()
    {
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => Build(typeof(SysProbeRootConfiguration)));

        Assert.Contains("sys.probe.happened", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithPlatformKinds_AddsSysKinds()
    {
        NotificationCatalog catalog = Build(typeof(ProbeRootConfiguration)).WithPlatformKinds([ProbeKinds.Sys]);

        Assert.True(catalog.TryGet("sys.probe.happened", out _));
        Assert.True(catalog.TryGet("pr.probe-root.happened", out _));
        Assert.Equal(2, catalog.Kinds.Count);
    }

    [Fact]
    public void WithPlatformKinds_RefusesANonSysKind()
    {
        NotificationCatalog catalog = Build(typeof(ProbeRootConfiguration));

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => catalog.WithPlatformKinds([ProbeKinds.OtherSchema]));

        Assert.Contains("dm.probe-root.happened", exception.Message, StringComparison.Ordinal);
        Assert.Contains("sys", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void WithPlatformKinds_RefusesADuplicateName()
    {
        NotificationCatalog catalog = Build(typeof(ProbeRootConfiguration)).WithPlatformKinds([ProbeKinds.Sys]);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => catalog.WithPlatformKinds([ProbeKinds.Sys]));

        Assert.Contains("sys.probe.happened", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RealHost_CatalogHoldsTheTaskKinds()
    {
        using IServiceScope scope = factory.Services.CreateScope();
        NotificationCatalog catalog = scope.ServiceProvider.GetRequiredService<NotificationCatalog>();

        Assert.True(catalog.TryGet("sys.task.failed", out _));
        Assert.True(catalog.TryGet("sys.task.succeeded", out _));
    }

    [Fact]
    public void Create_RefusesMalformedName()
    {
        Assert.Throws<ArgumentException>(() => NotificationKind.Create("Bad Name", ProbeTexts.HappenedTitle));
        Assert.Throws<ArgumentException>(() => NotificationKind.Create("pr.too-short", ProbeTexts.HappenedTitle));
    }

    [Fact]
    public void RealHost_StartsWithCatalog()
    {
        using IServiceScope scope = factory.Services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<NotificationCatalog>());
    }
}
