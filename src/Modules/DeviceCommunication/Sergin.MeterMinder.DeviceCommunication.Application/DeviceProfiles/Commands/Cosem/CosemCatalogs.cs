using Sergin.MeterMinder.DeviceCommunication.Domain.Devices;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards;
using Sergin.MeterMinder.DeviceCommunication.Domain.DeviceStandards.Cosem;

namespace Sergin.MeterMinder.DeviceCommunication.Application.DeviceProfiles.Commands.Cosem;

internal static class CosemCatalogs
{
    /// <summary>
    /// The guided requests of a device of model <paramref name="modelId"/>: the ones its model profile's standard (Generic without
    /// a profile) has for the model's kind (Meter while the model's copy has not arrived).
    /// </summary>
    public static async Task<CosemCatalog> CatalogForAsync(
        this IDeviceRepository copies, DeviceStandardRegistry standards, DeviceModelReference? modelId, DeviceModelProfile? model,
        CancellationToken cancellationToken)
    {
        DeviceModel? copy = modelId is null ? null : await copies.GetModelAsync(modelId, cancellationToken);

        return standards.CatalogOf(model?.Standard ?? DeviceStandardCode.Generic, copy?.Kind ?? DeviceKind.Meter);
    }
}
