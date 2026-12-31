using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Sergin.MeterMinder.DeviceCommunication.Application.Contracts.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem.Shapes;
using Sergin.SharedKernel.Application.Localizations;
using Sergin.SharedKernel.Infrastracture.Data;

namespace Sergin.MeterMinder.DeviceCommunication.Infrastructure.DeviceModelProfiles;

/// <summary>
/// At start: every loaded device standard has a name and the other texts it names, and every standard a live model profile stores is loaded. Otherwise start
/// stops and names the codes, since a device of a missing standard can be neither read nor shown. A database that cannot be read
/// is a warning only: whether it must be there is not this check's to say.
/// </summary>
/// <remarks>Public, because the Connector host removes it by type and lets the listener add it after the schema check.</remarks>
public sealed partial class DeviceStandardsCheck(
    DeviceStandardRegistry standards,
    TextCatalog texts,
    IServiceScopeFactory scopes,
    ILogger<DeviceStandardsCheck> logger) : IHostedService
{
    /// <exception cref="InvalidOperationException">A standard has no name or names an undeclared text, or a stored one is not loaded.</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        foreach (IDeviceStandard standard in standards.All)
        {
            texts.NameOf(standard);
            texts.DescriptionOf(standard);
            texts.LogicalNameHintOf(standard);
            CheckCosemTexts(standard);
        }

        IReadOnlyList<string> stored;
        try
        {
            stored = await StoredCodesAsync(cancellationToken);
        }
        catch (DbException ex)
        {
            LogNotChecked(logger, ex);
            return;
        }

        // As text: a stored code that is badly formed is named too.
        string[] missing = [.. stored.Except(standards.All.Select(standard => standard.Code.Value), StringComparer.Ordinal)];
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"Device models use device standards that this host does not load: {string.Join(", ", missing)}. Add their integrations to DeviceCommunicationIntegrations.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void CheckCosemTexts(IDeviceStandard standard)
    {
        IEnumerable<string?> keys =
        [
            .. standard.Objects.Objects.Select(item => item.NameKey),
            .. standard.Objects.Objects.SelectMany(item => item.Methods ?? []).Select(method => method.HelpKey),
            .. standard.Catalog.Entries.SelectMany(entry => new[] { entry.LabelKey, entry.ConfirmKey }),
            .. standard.ClassNameKeys.Values,
            .. standard.Objects.Objects.SelectMany(item => item.Attributes ?? []).SelectMany(attribute => KeysOf(attribute.Shape)),
            .. standard.Catalog.Entries.SelectMany(entry => KeysOf(entry.Shape)),
        ];

        foreach (string? key in keys)
        {
            texts.CosemTextOf(key);
        }
    }

    private static IEnumerable<string?> KeysOf(CosemShape? shape) => shape switch
    {
        CosemScalar scalar => (scalar.Choices ?? []).Select(choice => choice.LabelKey).Append(scalar.OtherKey),
        CosemStructure structure => structure.Fields.SelectMany(field => KeysOf(field.Shape).Append(field.LabelKey)),
        CosemList list => KeysOf(list.Item),
        CosemDependent dependent => dependent.Cases.Values.SelectMany(KeysOf),
        CosemKeyed keyed => keyed.Items.SelectMany(item => KeysOf(item.Shape).Append(item.LabelKey)),
        _ => [],
    };

    private async Task<IReadOnlyList<string>> StoredCodesAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = scopes.CreateScope();
        using DbConnection connection = await scope.ServiceProvider.GetRequiredService<IDbConnectionFactory>().CreateConnectionAsync();
        await using DbCommand command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT standard FROM dc.device_model_profile WHERE deleted_at_utc IS NULL ORDER BY standard;";

        var codes = new List<string>();
        await using DbDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            codes.Add(reader.GetString(0));
        }

        return codes;
    }

    [LoggerMessage(LogLevel.Warning, "The stored device standards were not checked: the database could not be read.")]
    private static partial void LogNotChecked(ILogger logger, Exception exception);
}
