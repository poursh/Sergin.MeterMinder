using Sergin.MeterMinder.Connector.Application.Configurations.DeviceProfiles;
using Sergin.MeterMinder.Connector.Application.Contracts.DeviceProfiles.Commands.Cosem;
using Sergin.MeterMinder.Connector.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.Connector.Presentation.Blazor.DeviceProfiles.Cosem;

/// <summary>How a request is named on the page: its catalog entry's label, or for a free-form request its operation, object and index.</summary>
internal static class CosemRequestText
{
    public static string Label(IStringLocalizer localizer, CosemRequestItem item)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(item);

        return item.CatalogEntry is { } key && CosemUiTexts.EntryLabel(key) is { } label
            ? localizer.Text(label)
            : FreeForm(localizer, item.Operation, item.ClassId, item.Obis, item.Index);
    }

    public static string FreeForm(IStringLocalizer localizer, CosemOperation operation, int classId, string obis, int index)
    {
        ArgumentNullException.ThrowIfNull(localizer);

        return localizer.Text(CosemUiTexts.FreeFormLabel, new
        {
            Operation = localizer.Text(DeviceProfileTexts.OperationValues.For(operation)),
            Obis = obis,
            ClassId = classId,
            Index = index,
        });
    }
}
