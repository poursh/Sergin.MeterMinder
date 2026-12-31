using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Sergin.MeterMinder.DeviceCommunication;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.IntegrationTests;

namespace Sergin.MeterMinder.IntegrationTests.All.DeviceCommunication;

/// <summary>The integrations a host loads, and who may reference them.</summary>
[Collection(nameof(IntegrationTestCollection))]
public sealed class DeviceCommunicationIntegrationsTests(SerginWebApiFactory<Program> factory)
{
    [Fact]
    public void Listed_assemblies_bring_fid2_and_goldcard()
        => Assert.Equal(["generic", "fid2", "goldcard-dcu"], CodesOf(factory.Services));

    [Fact]
    public void Both_hosts_know_the_same_standards()
    {
        HostApplicationBuilder builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Sergin:ConnectionStrings:Database"] = Environment.GetEnvironmentVariable("Sergin__ConnectionStrings__Database"),
            ["Sergin:ApplicationName"] = "test",
        });
        builder.AddSerginWorker([new DeviceCommunicationModule()], "connector");
        using IHost worker = builder.Build();

        Assert.Equal(CodesOf(factory.Services), CodesOf(worker.Services));
    }

    [Fact]
    public void Every_standard_has_a_declared_name()
    {
        TextCatalog texts = factory.Services.GetRequiredService<TextCatalog>();

        Assert.Equal(
            ["Generic", "FID2", "Goldcard DCU"],
            factory.Services.GetRequiredService<DeviceStandardRegistry>().All.Select(standard => texts.NameOf(standard).Default));
    }

    [Fact]
    public void Every_standard_has_its_own_help_texts()
    {
        TextCatalog texts = factory.Services.GetRequiredService<TextCatalog>();
        IReadOnlyList<IDeviceStandard> standards = factory.Services.GetRequiredService<DeviceStandardRegistry>().All;

        Assert.Equal(
            [
                "The system title of each device is entered by hand.",
                "The system title of each device is derived from its name.",
                "The DCU signs in with a password. It needs no keys and no system title.",
            ],
            standards.Select(standard => texts.DescriptionOf(standard)?.Default));
        Assert.Equal(
            [
                "1 to 16 printable ASCII characters.",
                "Three letters, then 13 digits, such as SRG0010712345678.",
                "The DCU number: 1 to 16 printable ASCII characters.",
            ],
            standards.Select(standard => texts.LogicalNameHintOf(standard)?.Default));
    }

    [Fact]
    public void Core_references_no_integration()
    {
        string[] core = [.. Projects("Sergin.MeterMinder.DeviceCommunication.*")];

        Assert.NotEmpty(core);
        Assert.All(core, project => Assert.DoesNotContain(".Integrations.", ReferencesOf(project), StringComparison.Ordinal));
    }

    [Fact]
    public void Integrations_do_not_reference_each_other()
    {
        string[] integrations = [.. Projects("Integrations")];

        Assert.Equal(2, integrations.Length);
        Assert.All(integrations, project => Assert.DoesNotContain(".Integrations.", ReferencesOf(project), StringComparison.Ordinal));
    }

    private static IEnumerable<string> CodesOf(IServiceProvider services)
        => services.GetRequiredService<DeviceStandardRegistry>().All.Select(standard => standard.Code.Value);

    // The composition root's own folder has no suffix, so "Sergin.MeterMinder.DeviceCommunication.*" leaves it out by its dot.
    private static IEnumerable<string> Projects(string folders)
        => Directory.GetDirectories(Path.Combine(RepositoryRoot(), "src", "Modules", "DeviceCommunication"), folders)
            .Where(folder => Path.GetFileName(folder) != "Sergin.MeterMinder.DeviceCommunication")
            .SelectMany(folder => Directory.GetFiles(folder, "*.csproj", SearchOption.AllDirectories));

    private static string ReferencesOf(string project)
        => string.Join('\n', File.ReadLines(project).Where(line => line.Contains("ProjectReference", StringComparison.Ordinal)));

    private static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Sergin.MeterMinder.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }
}
